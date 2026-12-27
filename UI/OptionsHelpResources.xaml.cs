using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace NINA.Plugin.QualitySessionMeter.UI;

public partial class OptionsHelpResources : ResourceDictionary {
    public OptionsHelpResources() {
        InitializeComponent();
    }

    private void CopyLevel(object sender, RoutedEventArgs e) {
        if (sender is not Button { DataContext: QualitySessionMeterPlugin plugin, Tag: string tag }) return;
        var level = (Settings.Strictness)int.Parse(tag);
        var answer = MessageBox.Show($"Replace all your limits with the values of {Settings.LimitPresets.Title(level)}?", "QualitySessionMeter",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (answer == MessageBoxResult.Yes) plugin.Settings.CopyToExpert(level);
    }

    private void DashboardPasswordLostFocus(object sender, KeyboardFocusChangedEventArgs e) {
        if (sender is not PasswordBox box || string.IsNullOrEmpty(box.Password)) return;
        if (box.DataContext is QualitySessionMeterPlugin plugin) {
            plugin.Settings.SetWebDashboardPassword(box.Password);
            box.Clear();
        }
    }

    private void ClearDashboardPassword(object sender, RoutedEventArgs e) {
        if (sender is Button button && button.DataContext is QualitySessionMeterPlugin plugin) {
            plugin.Settings.ClearWebDashboardPassword();
        }
    }

    private void ForgetEarlierNights(object sender, RoutedEventArgs e) {
        if (sender is not Button button) return;
        var answer = MessageBox.Show("Forget the saved best frames of every target? Each target then starts again from its next night. This cannot be undone.",
            "Forget earlier nights", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;
        Core.SignalWeightHistory.Shared.Forget();
        Say(button, "Forgotten");
        button.IsEnabled = false;
    }

    private void ChooseSessionFolder(object sender, RoutedEventArgs e) {
        if (sender is not Button button || button.DataContext is not QualitySessionMeterPlugin plugin) return;
        string start = System.IO.Directory.Exists(plugin.Settings.SessionOutputDirectory) ? plugin.Settings.SessionOutputDirectory : "";
#if NETFRAMEWORK
        using var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = "Session reports folder", SelectedPath = start };
        string chosen = dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK ? dialog.SelectedPath : null;
#else
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Session reports folder", Multiselect = false, InitialDirectory = start };
        string chosen = dialog.ShowDialog() == true ? dialog.FolderName : null;
#endif
        if (string.IsNullOrEmpty(chosen)) return;
        plugin.Settings.SessionOutputDirectory = chosen;
        plugin.Settings.SessionStorageModeIndex = 1;
    }

    private void CopyDashboardAddress(object sender, RoutedEventArgs e) {
        if (sender is not Button button || button.DataContext is not QualitySessionMeterPlugin plugin) return;
        var address = plugin.WebDashboardAddress;
        if (string.IsNullOrWhiteSpace(address) || address.Contains('<')) {
            Say(button, "No network");
            return;
        }

        try {
            Clipboard.SetText(address);
            Say(button, "Copied");
        } catch {
            Say(button, "Not copied");
        }
    }

    private static void Say(Button button, string text) { if (button.Content is TextBlock label) label.Text = text; }
}
