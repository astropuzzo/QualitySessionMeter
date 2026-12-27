using NINA.Core.Utility.ColorSchema;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Image.Interfaces;
using NINA.Plugin.QualitySessionMeter.Core;
using NINA.Plugin.QualitySessionMeter.Models;
using NINA.Plugin.QualitySessionMeter.Settings;
using NINA.Plugin.QualitySessionMeter.Testing;
using NINA.Plugin.QualitySessionMeter.UI;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.Mediator;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal static class Program {
    private static string output;
    private static int unreadable;

    [STAThread]
    private static int Main(string[] args) {
        // WPF draws nothing while the desktop session is locked unless this is set.
        AppContext.SetSwitch("Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable", true);
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        output = Path.GetFullPath(args.FirstOrDefault() ?? "visual-output");
        Directory.CreateDirectory(output);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());

        var settings = new QualitySettings(new InMemoryPluginOptionsAccessor()) { Enabled = true, RejectedFileChoice = 1, MonitoringScopeIndex = 0 };
        settings.SetImageScale(GuideScale.ArcsecPerPixel(800, 3.76));
        var runtime = new QualitySessionRuntime(None<IProfileService>(), None<IImageSaveMediator>(), None<IGuiderMediator>(), None<ISequenceMediator>(), settings);
        InstallTheme("Persian");
        var panel = new PanelViewModel(runtime, null, null, null);
        // A real night when one is given, otherwise a generated one; both go through the plugin's own review.
        string night = args.Length > 1 ? args[1] : SampleNight.Write(Path.Combine(output, "night"));
        var review = panel.ReviewNightAsync(night, new FitsPixels(), Path.Combine(output, "report"), new SignalWeightHistory());
        while (!review.IsCompleted) Pump();
        review.GetAwaiter().GetResult();
        if (panel.Frames.Count == 0) { Console.Error.WriteLine("The night has no frames: " + panel.PastSessionSummary); return 1; }

        WriteWebPage(panel);
        if (args.Contains("--web")) return 0;

        var options = new OptionsPage(settings);
        foreach (string theme in new[] { "Persian", "Light", "Dark", "High Contrast" }) {
            InstallTheme(theme);
            string name = theme.Replace(" ", "").ToLowerInvariant();
            Render(new Resources(), "NINA.Plugin.QualitySessionMeter.UI.QualitySessionMeterDockable_Dockable", new Dock(panel), 1100, 1500, $"panel-simple-{name}.png");
            Render(new Resources(), "QualitySessionMeter_Options", options, 900, 1250, $"options-simple-{name}.png");
        }
        InstallTheme("Persian");
        panel.SelectedFrame = panel.Frames.LastOrDefault(f => f.Status == FrameStatus.Accepted);
        Render(new Resources(), "NINA.Plugin.QualitySessionMeter.UI.QualitySessionMeterDockable_Dockable", new Dock(panel), 420, 1800, "panel-simple-narrow.png");
        panel.SelectedFrame = null;
        settings.CopyToExpert(Strictness.Balanced);
        Render(new Resources(), "NINA.Plugin.QualitySessionMeter.UI.QualitySessionMeterDockable_Dockable", new Dock(panel), 1100, 2000, "panel-expert.png");
        Render(new Resources(), "QualitySessionMeter_Options", options, 900, 1500, "options-expert.png");
        Render(new Resources(), "QualitySessionMeter_Options", options, 900, 4200, "options-expert-open.png", open: true);
        settings.Enabled = false;
        Render(new Resources(), "NINA.Plugin.QualitySessionMeter.UI.QualitySessionMeterDockable_Dockable", new Dock(new PanelViewModel(runtime, null, null, null)), 700, 700, "panel-off.png");
        settings.Enabled = true;
        Render(new Resources(), "NINA.Plugin.QualitySessionMeter.UI.QualitySessionMeterDockable_Dockable", new Dock(new PanelViewModel(runtime, null, null, null)), 700, 700, "panel-waiting.png");

        Console.WriteLine($"{Directory.GetFiles(output, "*.png").Length} images in {output}. {unreadable} texts below 4.5:1.");
        app.Shutdown();
        return unreadable == 0 ? 0 : 1;
    }

    // What the phone page receives, made from the reviewed night by the plugin's own code.
    private static void WriteWebPage(PanelViewModel panel) {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Public;
        var bridge = typeof(QualitySessionMobileBridge); var toJson = bridge.GetMethod("MobileFrame", hidden);
        var results = panel.Frames.OrderBy(f => f.FrameIndex).ToArray();
        var frames = results.Select(f => toJson.Invoke(null, new object[] { f })).ToArray();
        int Count(FrameStatus status) => results.Count(f => f.Status == status);
        int usable = results.Count(f => f.IsUsable), rejected = Count(FrameStatus.Rejected);
        File.WriteAllText(Path.Combine(output, "snapshot.json"), System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object> {
            ["available"] = true, ["mode"] = new { enabled = true }, ["frames"] = frames, ["currentFrame"] = frames[^1],
            ["summary"] = new { captured = frames.Length, accepted = Count(FrameStatus.Accepted), warning = Count(FrameStatus.Warning), rejected, usable,
                learning = Count(FrameStatus.Learning), errors = Count(FrameStatus.Error), acceptanceRate = usable * 100.0 / Math.Max(1, usable + rejected) }
        }));
        File.WriteAllText(Path.Combine(output, "dashboard.html"), (string)bridge.Assembly.GetType("NINA.Plugin.QualitySessionMeter.Core.WebDashboardPage").GetField("Html", hidden).GetRawConstantValue());
    }

    public sealed record Dock(PanelViewModel Panel);
    public sealed record OptionsPage(QualitySettings Settings) {
        public string SessionReportStatus => "Session reports saved.";
        public string GuideLimitsInPixels => GuideScale.Limits(800, 3.76, Settings.MaxGuideRms, Settings.ExcursionThreshold, Settings.HardExcursionThreshold);
        public string WebDashboardAddress { get => "http://192.168.1.54:18974/"; set { } }
        public string WebDashboardStatus => "Running";
    }

    private static void InstallTheme(string name) {
        var schema = ColorSchemas.ReadColorSchemas().Items.First(s => s.Name == name);
        var resources = Application.Current.Resources;
        resources.MergedDictionaries.Clear(); resources.Clear();
        foreach (var property in typeof(ColorSchema).GetProperties().Where(p => p.PropertyType == typeof(Color))) {
            var brush = new SolidColorBrush((Color)property.GetValue(schema)); brush.Freeze();
            resources[property.Name[..^"Color".Length] + "Brush"] = brush;
        }
        foreach (string style in new[] { "Button", "Path", "TextBlock", "TextBox", "TabControl", "CheckBox", "DataGrid", "ListView", "GroupBox", "RepeatButton", "ToggleButton", "Expander", "ScrollViewer", "ComboBox", "ProgressBar", "Tooltip" })
            resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/NINA.WPF.Base;component/Resources/Styles/{style}.xaml") });
    }

    private static void Render(ResourceDictionary dictionary, string key, object context, int width, int height, string file, bool open = false) {
        var content = new ContentControl { Content = context, ContentTemplate = (DataTemplate)dictionary[key], HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
        var host = new Border { Width = width, Height = height, Child = content, Background = (Brush)Application.Current.Resources["BackgroundBrush"] };
        // Windows are limited to the screen height; a canvas lets the page be as long as it needs.
        var canvas = new Canvas(); canvas.Children.Add(host);
        var window = new Window { Width = width, Height = 900, Content = canvas, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Left = -30000, Top = -30000 };
        window.Show(); Pump();
        if (open) { foreach (var expander in Descendants<Expander>(host)) expander.IsExpanded = true; Pump(); }
        host.Measure(new Size(width, height)); host.Arrange(new Rect(0, 0, width, height)); host.UpdateLayout(); Pump();
        CheckReadable(host, file);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(host);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(Path.Combine(output, file))) encoder.Save(stream);
        window.Close(); Pump();
    }

    // The red night theme is dim on purpose: its own text is about 1.6:1. There QSM must only not be dimmer than N.I.N.A.
    private static void CheckReadable(DependencyObject root, string file) {
        var background = ((SolidColorBrush)Application.Current.Resources["BackgroundBrush"]).Color;
        double native = Contrast(((SolidColorBrush)Application.Current.Resources["PrimaryBrush"]).Color, background), needed = Math.Min(4.5, native * .75);
        foreach (var text in Descendants<TextBlock>(root).Where(t => t.IsVisible && !string.IsNullOrWhiteSpace(t.Text) && t.Foreground is SolidColorBrush)) {
            Color behind = background; double opacity = 1;
            for (DependencyObject at = text; at != null; at = VisualTreeHelper.GetParent(at)) {
                if (at is UIElement e) opacity *= e.Opacity;
                Brush fill = at switch { Border b => b.Background, Panel p => p.Background, _ => null };
                if (fill is SolidColorBrush { Color.A: 255 } solid) { behind = solid.Color; break; }
            }
            var button = Ancestor<Button>(text);
            if (button is { IsEnabled: false }) continue;
            double ratio = Contrast(Blend(((SolidColorBrush)text.Foreground).Color, behind, opacity), behind);
            if (ratio >= (button != null ? Math.Min(needed, 3) : needed)) continue;
            unreadable++;
            Console.WriteLine($"{file}: {ratio:0.0}:1 (needs {needed:0.0}) \"{text.Text[..Math.Min(50, text.Text.Length)]}\"");
        }
    }

    private static Color Blend(Color a, Color b, double k) => Color.FromRgb((byte)(a.R * k + b.R * (1 - k)), (byte)(a.G * k + b.G * (1 - k)), (byte)(a.B * k + b.B * (1 - k)));
    private static double Contrast(Color a, Color b) {
        static double Channel(byte v) { double c = v / 255.0; return c <= .03928 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4); }
        static double Light(Color c) => .2126 * Channel(c.R) + .7152 * Channel(c.G) + .0722 * Channel(c.B);
        double x = Light(a), y = Light(b); return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }
    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T hit) yield return hit;
            foreach (var deeper in Descendants<T>(child)) yield return deeper;
        }
    }
    private static T Ancestor<T>(DependencyObject from) where T : class {
        for (var at = from; at != null; at = VisualTreeHelper.GetParent(at)) if (at is T hit) return hit;
        return null;
    }
    private static void Pump() {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    // The panel never calls the camera, guider or sequencer here, so every one of them answers with nothing.
    private static T None<T>() where T : class => DispatchProxy.Create<T, Nothing>();
    public class Nothing : DispatchProxy {
        protected override object Invoke(MethodInfo method, object[] args) => method.ReturnType.IsValueType && method.ReturnType != typeof(void) ? Activator.CreateInstance(method.ReturnType) : null;
    }
}
