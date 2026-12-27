using NINA.Plugin.QualitySessionMeter.Models;
using System;
using System.Collections;
using System.Collections.Specialized;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NINA.Plugin.QualitySessionMeter.UI;

/// <summary>The session at a glance: one bar per frame, as tall as its quality, in the colour of its verdict.</summary>
public sealed class VerdictStripControl : FrameworkElement {
    private const int Shown = 160;
    private const double Left = 30, Top = 18, Bottom = 18;

    public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty.Register(nameof(ItemsSource), typeof(IEnumerable), typeof(VerdictStripControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, e) => ((VerdictStripControl)d).Observe(e.OldValue, e.NewValue)));
    public static readonly DependencyProperty SelectedFrameProperty = DependencyProperty.Register(nameof(SelectedFrame), typeof(FrameQualityResult), typeof(VerdictStripControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public IEnumerable ItemsSource { get => (IEnumerable)GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }
    public FrameQualityResult SelectedFrame { get => (FrameQualityResult)GetValue(SelectedFrameProperty); set => SetValue(SelectedFrameProperty, value); }

    private FrameQualityResult[] frames = Array.Empty<FrameQualityResult>();
    private double step;
    private int hovered = -1;

    public VerdictStripControl() {
        ToolTipService.SetInitialShowDelay(this, 150);
        ToolTipService.SetShowDuration(this, 30000);
        Cursor = Cursors.Hand;
    }

    private void Observe(object before, object after) {
        if (before is INotifyCollectionChanged old) old.CollectionChanged -= Changed;
        if (after is INotifyCollectionChanged now) now.CollectionChanged += Changed;
    }
    private void Changed(object sender, NotifyCollectionChangedEventArgs e) => InvalidateVisual();

    protected override void OnRender(DrawingContext dc) {
        double width = ActualWidth, height = ActualHeight;
        if (width < 80 || height < 60) return;
        frames = ItemsSource?.Cast<object>().OfType<FrameQualityResult>().TakeLast(Shown).ToArray() ?? Array.Empty<FrameQualityResult>();
        // Without a background the empty parts would not react to the mouse.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, width, height));
        var text = TryFindResource("PrimaryBrush") as Brush ?? SystemColors.ControlTextBrush;
        var line = new Pen(TryFindResource("BorderBrush") as Brush ?? VerdictColors.Neutral, 1);
        double plot = height - Top - Bottom, bottom = height - Bottom;
        void Label(string value, double x, double y, bool centred = false) {
            var label = Text(value, text);
            dc.DrawText(label, new Point(centred ? Math.Max(Left, Math.Min(width - label.Width, x - label.Width / 2)) : x, y));
        }
        dc.DrawLine(line, new Point(Left, Top), new Point(width, Top));
        dc.DrawLine(line, new Point(Left, bottom), new Point(width, bottom));
        Label("100", 2, Top - 7); Label("0", 14, bottom - 8);
        if (frames.Length == 0) { Label("One bar per frame will appear here.", Left + 8, Top + plot / 2 - 7); return; }

        step = Math.Min(22, (width - Left - 2) / frames.Length);
        double bar = Math.Max(1, step - (step > 5 ? 2 : .5)), lastMark = -100;
        int every = Math.Max(1, (int)Math.Ceiling(44 / step));
        for (int i = 0; i < frames.Length; i++) {
            var frame = frames[i];
            double x = Left + 2 + i * step;
            bool scored = frame.Status is not (FrameStatus.Learning or FrameStatus.Error);
            double tall = scored ? Math.Max(4, plot * Math.Min(100, Math.Max(0, frame.OverallQuality)) / 100) : 4;
            if (ReferenceEquals(frame, SelectedFrame)) dc.DrawRectangle(null, new Pen(text, 1.5), new Rect(x - 1.5, Top - 1, bar + 3, plot + 2));
            dc.DrawRectangle(VerdictColors.Of(frame.Status), null, new Rect(x, bottom - tall, bar, tall));
            // The letter says what failed, so the verdict does not depend on seeing colour.
            string mark = frame.Status == FrameStatus.Rejected ? Letters(frame, step) : frame.Status == FrameStatus.Warning ? "?" : "";
            if (mark.Length > 0 && x - lastMark >= 12) { Label(mark, x + bar / 2, 0, true); lastMark = x; }
            if (i % every == 0) Label(frame.FrameIndex.ToString(CultureInfo.InvariantCulture), x + bar / 2, bottom + 2, true);
        }
    }

    private static string Letters(FrameQualityResult frame, double step) {
        string all = RejectionVisual.GetIcons(frame);
        return step >= 16 || all.Length < 2 ? all : all.Substring(0, 1);
    }

    private FormattedText Text(string value, Brush brush) =>
        new(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private int IndexAt(Point p) {
        int index = step > 0 ? (int)((p.X - Left - 2) / step) : -1;
        return p.X >= Left && index >= 0 && index < frames.Length ? index : -1;
    }

    protected override void OnMouseMove(MouseEventArgs e) {
        base.OnMouseMove(e);
        int index = IndexAt(e.GetPosition(this));
        if (index == hovered) return;
        hovered = index;
        ToolTipService.SetToolTip(this, index < 0 ? null : StarEvidencePresentation.CreateTooltip(frames[index],
            $"Frame {frames[index].FrameIndex}, {frames[index].TimestampUtc.ToLocalTime():HH:mm}\n{frames[index].DecisionSummary}"));
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) {
        base.OnMouseLeftButtonDown(e);
        int index = IndexAt(e.GetPosition(this));
        if (index >= 0) SelectedFrame = frames[index];
    }
}

/// <summary>Verdict colours, at least 3:1 against the light and dark N.I.N.A. backgrounds. Always shown together with a word or a letter.</summary>
public static class VerdictColors {
    private static readonly Brush[] Day = { Frozen(0x2E, 0x9E, 0x5B), Frozen(0xB7, 0x79, 0x1F), Frozen(0xE0, 0x52, 0x52), Frozen(0x7D, 0x85, 0x8C) };
    // The red night theme of N.I.N.A. protects dark-adapted eyes, so nothing in it may be bright or green.
    private static readonly Brush[] Night = { Frozen(0x5E, 0x2A, 0x20), Frozen(0x8A, 0x3A, 0x12), Frozen(0xC0, 0x18, 0x18), Frozen(0x44, 0x37, 0x30) };
    // Frozen brushes are free-threaded, so any window of the panel can use them.
    private static Brush Frozen(byte r, byte g, byte b) { var brush = new SolidColorBrush(Color.FromRgb(r, g, b)); brush.Freeze(); return brush; }

    private static Brush[] Current {
        get {
            // Night theme: a very dark background with text that is dark as well.
            static double Light(object brush) => brush is SolidColorBrush { Color: var c } ? .2126 * c.R + .7152 * c.G + .0722 * c.B : 255;
            var app = Application.Current;
            return app != null && Light(app.TryFindResource("BackgroundBrush")) < 30 && Light(app.TryFindResource("PrimaryBrush")) < 70 ? Night : Day;
        }
    }
    public static Brush Neutral => Current[3];

    public static Brush Of(FrameStatus status) => Current[status switch { FrameStatus.Accepted => 0, FrameStatus.Warning => 1, FrameStatus.Rejected => 2, _ => 3 }];
    public static Brush Of(CheckState state) => Current[state switch { CheckState.Passed => 0, CheckState.Review => 1, CheckState.Rejected => 2, _ => 3 }];
}

/// <summary>Turns a frame verdict or a check state into its colour.</summary>
public sealed class VerdictColorConverter : System.Windows.Data.IValueConverter {
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch {
        FrameStatus status => VerdictColors.Of(status),
        CheckState state => VerdictColors.Of(state),
        _ => VerdictColors.Neutral
    };
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
