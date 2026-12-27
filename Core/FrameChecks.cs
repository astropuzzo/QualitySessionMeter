using NINA.Plugin.QualitySessionMeter.Models;
using NINA.Plugin.QualitySessionMeter.Settings;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace NINA.Plugin.QualitySessionMeter.Core;

/// <summary>
/// Sums up about twenty rules as the six questions a person asks of a frame. The rules decide the verdict;
/// this only groups their outcome, so the six rows can never disagree with it.
/// </summary>
public static class FrameChecks {
    public const string Guiding = "Guiding", Shape = "Star shape", Width = "Star width", Clouds = "Clouds and sky", Halo = "Halo", Weight = "Signal weight";

    public static string CheckOf(string code) => code switch {
        "GUIDE_RMS" or "SUSTAINED_GUIDE_EXCURSION" or "HARD_GUIDE_EXCURSION" or "GUIDE_DATA_UNAVAILABLE" => Guiding,
        "STAR_SHAPE_CONFIRMED" or "BORDERLINE_STAR_SHAPE" or "STELLAR_CHECK_UNAVAILABLE" => Shape,
        "STAR_SIZE_INCREASE" => Width,
        "STELLAR_HALO" => Halo,
        "LOW_SIGNAL_WEIGHT" => Weight,
        _ => Clouds
    };

    public static List<FrameCheck> Build(FrameQualityResult frame, QualitySettings settings) {
        var image = frame.ImageEvidence;
        bool learning = frame.Status == FrameStatus.Learning;
        CheckState State(string check, bool active, bool measured, bool comparable = true) =>
            !active ? CheckState.Off
            : frame.RejectReasons.Any(r => CheckOf(r) == check) ? CheckState.Rejected
            : !measured ? CheckState.NotMeasured
            : frame.ReviewReasons.Any(r => CheckOf(r) == check) ? CheckState.Review
            : comparable ? CheckState.Passed : CheckState.Learning;
        bool stars = settings.ImageEvidenceEnabled;

        bool guiding = settings.EnableGuideRms || settings.EnableHardExcursion || settings.EnableSustainedExcursion;
        bool guided = double.IsFinite(frame.GuideRmsArcsec);
        var codes = frame.RejectReasons.Concat(frame.ReviewReasons).ToArray();
        string guideNote = !guided ? (codes.Contains("GUIDE_DATA_UNAVAILABLE") ? "the guider sent no data" : "not guided")
            : codes.Contains("GUIDE_RMS") ? $"average error over the limit of {N(settings.MaxGuideRms, "0.0#")}\""
            : codes.Contains("HARD_GUIDE_EXCURSION") ? $"a jump of {N(frame.MaxGuideExcursionArcsec, "0.0")}\", limit {N(settings.HardExcursionThreshold, "0.0#")}\""
            : codes.Contains("SUSTAINED_GUIDE_EXCURSION") ? $"off target for {N(frame.SustainedGuideExcursionSeconds, "0")} s"
            : $"limit {N(settings.MaxGuideRms, "0.0#")}\", largest jump {N(frame.MaxGuideExcursionArcsec, "0.0")}\"";
        // The image pixel is what the error looks like in the picture; arcseconds are what the guider reports.
        string guideValue = !guided ? "N/A" : frame.GuideRmsText + (settings.ArcsecPerPixel > 0 ? $" ({N(frame.GuideRmsArcsec / settings.ArcsecPerPixel, "0.0")} px)" : "");
        if (frame.GuideFalsePositive) guideNote += "; the stars are round, so the frame is kept";

        string shapeValue = !image.Available ? "N/A" : image.Compromised ? "Distorted" : image.HasRescueMargin ? "Round" : "Slightly long";
        string shapeNote = !image.Available ? "too few clear stars to measure"
            : image.RemotePeakConfirmed || image.DoublePeakStrength >= image.Limits.MaxDoublePeakPercent / 100 ? "stars appear twice"
            : image.TailStrength >= image.Limits.MaxTailPercent / 100 ? "stars have a tail"
            : $"elongation {N(image.Eccentricity, "0.00")}, limit {N(image.Limits.MaxEccentricity, "0.00")}";

        bool counted = frame.StarCount >= 0, compared = double.IsFinite(frame.StarDeviationPercent);
        string cloudValue = image.PhotometryAvailable ? $"{N(image.RelativeFlux * 100, "0")}% star light" : compared ? $"{Signed(frame.StarDeviationPercent)} stars" : counted ? $"{frame.StarCount} stars" : "N/A";
        string cloudNote = compared
            ? (image.PhotometryAvailable ? $"stars {Signed(frame.StarDeviationPercent)}, " : "") + (double.IsFinite(frame.BackgroundDeviationPercent) ? $"sky {Signed(frame.BackgroundDeviationPercent)} against the last good frames" : "against the last good frames")
            : counted ? "waiting for frames to compare with" : "no star count";

        string widthNote = image.StarSizeComparable
            ? $"{N(image.StarSizeRatio, "0.00")} × the sharpest" + (settings.RejectWideStars ? $", limit {N(settings.MaxStarSizeRatio, "0.0#")} ×" : "") : "waiting for frames to compare with";
        string haloNote = image.HaloComparable ? (settings.RejectStellarHalo ? $"limit {N(settings.MaxHaloRatio, "0.0#")} ×" : "never rejects")
            : image.HaloMeasured ? "learning the normal glow" : "no star bright enough in the frame";
        string weightNote = image.SignalWeightComparable ? (settings.RejectLowSignalWeight ? $"limit {N(settings.MinSignalWeightPercent, "0")}%" : "never rejects")
            : "waiting for frames to compare with";

        return new List<FrameCheck> {
            new(Guiding, State(Guiding, guiding && (guided || codes.Contains("GUIDE_DATA_UNAVAILABLE")), guided), guideValue, guideNote),
            new(Shape, State(Shape, stars, image.Available), shapeValue, shapeNote),
            new(Width, State(Width, stars, image.FwhmPixels > 0, image.StarSizeComparable), frame.StarWidthText, widthNote),
            new(Clouds, State(Clouds, settings.EnableStarCount || stars, counted, compared && !learning), cloudValue, cloudNote),
            new(Halo, State(Halo, stars, image.HaloMeasured, image.HaloComparable), frame.HaloText, haloNote),
            new(Weight, State(Weight, stars, double.IsFinite(image.SignalWeight), image.SignalWeightComparable), frame.SignalWeightText, weightNote),
        };
    }

    private static string N(double value, string format) => double.IsFinite(value) ? value.ToString(format, CultureInfo.InvariantCulture) : "?";
    private static string Signed(double value) => value.ToString("+0;-0;0", CultureInfo.InvariantCulture) + "%";
}
