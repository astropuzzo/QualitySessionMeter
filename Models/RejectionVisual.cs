using NINA.Plugin.QualitySessionMeter.Core;
using System.Linq;

namespace NINA.Plugin.QualitySessionMeter.Models;

/// <summary>The letters over rejected frames in the panel, the phone page and the report: one for each of the six checks.</summary>
public static class RejectionVisual {
    public const string ErrorIcon = "!";
    public const string Legend = "G guiding, S star shape, W star width, C clouds and sky, H halo, L low signal weight";

    private static string Letter(string check) => check switch {
        FrameChecks.Guiding => "G", FrameChecks.Shape => "S", FrameChecks.Width => "W", FrameChecks.Halo => "H", FrameChecks.Weight => "L", _ => "C"
    };

    public static string GetIcons(FrameQualityResult frame) => frame == null ? ""
        : frame.Status == FrameStatus.Error ? ErrorIcon
        : string.Concat(frame.RejectReasons.Select(FrameChecks.CheckOf).Distinct().Select(Letter));

    public static string GetTooltip(FrameQualityResult frame) => frame == null ? "" : $"Frame {frame.FrameIndex}, {frame.StatusLabel}. {frame.WhyText}";
}
