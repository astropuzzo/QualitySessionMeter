using NINA.Plugin.QualitySessionMeter.Models;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NINA.Plugin.QualitySessionMeter.UI;

/// <summary>The tooltip of a frame: its verdict, the six checks and the measured stars.</summary>
public static class StarEvidencePresentation {
    // Built anew for each window; only the frozen image pixels are shared.
    public static object CreateTooltip(FrameQualityResult frame, string heading) {
        var panel = new StackPanel { MaxWidth = 460 };
        void Text(string value, bool strong = false) => panel.Children.Add(new TextBlock {
            Text = value, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1), FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal
        });
        Text(heading, true);
        foreach (var check in frame.Checks) if (check.State != CheckState.Off) Text($"{check.Name}: {check.StateText}. {check.Value}, {check.Note}.");
        if (frame.ImageEvidence.Preview is { } preview) {
            var image = new System.Windows.Controls.Image { Source = preview, Width = 270, Height = 108, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
            panel.Children.Add(image);
        }
        return panel;
    }
}
