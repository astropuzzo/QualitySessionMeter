using NINA.Plugin.QualitySessionMeter.Models;
using NINA.Plugin.QualitySessionMeter.Settings;
using System;
using System.Collections.Generic;
using System.Linq;

namespace NINA.Plugin.QualitySessionMeter.Core;

public sealed class CalibrationSuggestionEngine {
    public CalibrationSuggestion Evaluate(IReadOnlyList<FrameQualityResult> frames, QualitySettings settings) {
        if (frames == null || frames.Count == 0) return new CalibrationSuggestion();

        var last = frames.LastOrDefault(x => x.Status is FrameStatus.Accepted or FrameStatus.Warning);
        if (last == null) return new CalibrationSuggestion();

        var stable = frames
            .Where(x => x.SharesContextWith(last))
            .Where(x => x.Status == FrameStatus.Accepted)
            .Where(x => x.OverallQuality >= 80)
            .Where(x => double.IsNaN(x.ConfidenceScore) || x.ConfidenceScore >= 70)
            .TakeLast(Math.Max(settings.CalibrationWindow, 8))
            .ToArray();

        if (stable.Length < settings.CalibrationWindow) {
            return new CalibrationSuggestion {
                Available = false,
                Context = ContextText(last),
                SampleCount = stable.Length,
                Reason = $"Need {settings.CalibrationWindow} stable accepted frames; {stable.Length} available."
            };
        }

        var guideRms = Finite(stable.Select(x => x.GuideRmsArcsec)).ToArray();
        var excursions = Finite(stable.Select(x => x.MaxGuideExcursionArcsec)).ToArray();
        var starLoss = Finite(stable.Select(x => Math.Max(0, -x.StarDeviationPercent))).ToArray();
        var bgHigh = Finite(stable.Select(x => Math.Max(0, x.BackgroundDeviationPercent))).ToArray();
        var bgLow = Finite(stable.Select(x => Math.Max(0, -x.BackgroundDeviationPercent))).ToArray();

        // A very steady night must not produce a limit that rejects an error too small to widen a star.
        // The Strict level is that point, so a suggestion never goes below it.
        double Floor(string name) => LimitPresets.Value(name, Strictness.Strict, settings.ArcsecPerPixel);
        double floorRms = Floor(nameof(QualitySettings.MaxGuideRms)), floorExcursion = Floor(nameof(QualitySettings.ExcursionThreshold));

        double guideMedian = Median(guideRms);
        double guideMad = Mad(guideRms, guideMedian);
        double suggestedRms = double.IsNaN(guideMedian)
            ? settings.MaxGuideRms
            : Clamp(guideMedian + Math.Max(0.25, 4 * guideMad), Math.Min(floorRms, settings.AutoSafetyMaxGuideRms), settings.AutoSafetyMaxGuideRms);

        double p95Excursion = Percentile(excursions, 0.95);
        double suggestedExcursion = double.IsNaN(p95Excursion)
            ? settings.ExcursionThreshold
            : Clamp(p95Excursion * 1.50, Math.Min(floorExcursion, settings.AutoSafetyMaxExcursion), settings.AutoSafetyMaxExcursion);
        double suggestedHard = Clamp(
            Math.Max(suggestedExcursion * 2.0, double.IsNaN(p95Excursion) ? settings.HardExcursionThreshold : p95Excursion * 3.0),
            suggestedExcursion,
            settings.AutoSafetyMaxHardExcursion);

        double suggestedStars = SuggestedPercent(starLoss, Floor(nameof(QualitySettings.MaxStarLossPercent)), settings.AutoSafetyMaxStarLossPercent);
        double suggestedBgHigh = SuggestedPercent(bgHigh, Floor(nameof(QualitySettings.MaxBackgroundIncreasePercent)), settings.AutoSafetyMaxBackgroundPercent);
        double suggestedBgLow = SuggestedPercent(bgLow, Floor(nameof(QualitySettings.MaxBackgroundIncreasePercent)), settings.AutoSafetyMaxBackgroundPercent);

        return new CalibrationSuggestion {
            Available = true,
            Context = ContextText(last),
            SampleCount = stable.Length,
            SuggestedMaxGuideRms = suggestedRms,
            SuggestedExcursionThreshold = suggestedExcursion,
            SuggestedHardExcursionThreshold = suggestedHard,
            SuggestedMaxStarLossPercent = suggestedStars,
            SuggestedBackgroundIncreasePercent = suggestedBgHigh,
            SuggestedBackgroundDecreasePercent = suggestedBgLow,
            Reason = "Derived only from high-quality ACCEPTED frames in the same target/filter/exposure/camera context; rejected/warning frames do not train calibration."
        };
    }

    public static void Apply(CalibrationSuggestion s, QualitySettings settings) {
        if (Finite(s.SuggestedMaxGuideRms)) settings.MaxGuideRms = Math.Min(s.SuggestedMaxGuideRms, settings.AutoSafetyMaxGuideRms);
        if (Finite(s.SuggestedExcursionThreshold)) settings.ExcursionThreshold = Math.Min(s.SuggestedExcursionThreshold, settings.AutoSafetyMaxExcursion);
        if (Finite(s.SuggestedHardExcursionThreshold)) settings.HardExcursionThreshold = Math.Min(s.SuggestedHardExcursionThreshold, settings.AutoSafetyMaxHardExcursion);
        if (Finite(s.SuggestedMaxStarLossPercent)) settings.MaxStarLossPercent = Math.Min(s.SuggestedMaxStarLossPercent, settings.AutoSafetyMaxStarLossPercent);
        if (Finite(s.SuggestedBackgroundIncreasePercent)) settings.MaxBackgroundIncreasePercent = Math.Min(s.SuggestedBackgroundIncreasePercent, settings.AutoSafetyMaxBackgroundPercent);
        if (Finite(s.SuggestedBackgroundDecreasePercent)) settings.MaxBackgroundDecreasePercent = Math.Min(s.SuggestedBackgroundDecreasePercent, settings.AutoSafetyMaxBackgroundPercent);
    }

    /// <summary>
    /// True when the thresholds in use are within 15% of every suggested value. The suggestion moves a
    /// little with each new frame, and a change that small is not worth offering again.
    /// </summary>
    public static bool IsInEffect(CalibrationSuggestion s, QualitySettings settings) {
        if (s == null) return false;
        static bool Close(double suggested, double cap, double current) {
            if (!Finite(suggested)) return true;
            double target = Math.Min(suggested, cap);
            return Math.Abs(current - target) <= .15 * Math.Max(Math.Abs(target), 1e-9);
        }
        return Close(s.SuggestedMaxGuideRms, settings.AutoSafetyMaxGuideRms, settings.MaxGuideRms)
            && Close(s.SuggestedExcursionThreshold, settings.AutoSafetyMaxExcursion, settings.ExcursionThreshold)
            && Close(s.SuggestedHardExcursionThreshold, settings.AutoSafetyMaxHardExcursion, settings.HardExcursionThreshold)
            && Close(s.SuggestedMaxStarLossPercent, settings.AutoSafetyMaxStarLossPercent, settings.MaxStarLossPercent)
            && Close(s.SuggestedBackgroundIncreasePercent, settings.AutoSafetyMaxBackgroundPercent, settings.MaxBackgroundIncreasePercent);
    }

    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    private static double SuggestedPercent(double[] values, double floor, double cap) {
        double p95 = Percentile(values, 0.95);
        if (double.IsNaN(p95)) return Math.Min(cap, floor);
        return Math.Min(cap, Math.Max(floor, p95 * 3.0 + 3.0));
    }

    private static string ContextText(FrameQualityResult x) =>
        $"{x.Target} · {x.Filter} · {x.ExposureSeconds:0.###}s · gain {x.Gain} · {x.BinX}x{x.BinY} · {x.Camera}";

    private static IEnumerable<double> Finite(IEnumerable<double> values) =>
        values.Where(x => !double.IsNaN(x) && !double.IsInfinity(x) && x >= 0);

    private static double Median(double[] values) => Percentile(values, 0.5);

    private static double Mad(double[] values, double median) {
        if (values.Length == 0 || double.IsNaN(median)) return 0;
        return Median(values.Select(x => Math.Abs(x - median)).ToArray());
    }

    private static double Percentile(double[] values, double p) {
        if (values == null || values.Length == 0) return double.NaN;
        var sorted = values.OrderBy(x => x).ToArray();
        double index = Math.Clamp(p, 0, 1) * (sorted.Length - 1);
        int lo = (int)Math.Floor(index);
        int hi = (int)Math.Ceiling(index);
        if (lo == hi) return sorted[lo];
        double t = index - lo;
        return sorted[lo] * (1 - t) + sorted[hi] * t;
    }

    private static double Clamp(double value, double min, double max) => Math.Max(min, Math.Min(max, value));
}
