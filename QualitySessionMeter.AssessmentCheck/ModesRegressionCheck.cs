using NINA.Plugin.QualitySessionMeter.Core;
using NINA.Plugin.QualitySessionMeter.Models;
using NINA.Plugin.QualitySessionMeter.Settings;
using NINA.Plugin.QualitySessionMeter.Testing;

/// <summary>Simple and Expert mode, the strictness levels, and the cases that used to trap a session.</summary>
internal static class ModesRegressionCheck {
    public static void Run(Action<bool,string> check) {
        var store = new InMemoryPluginOptionsAccessor();
        var settings = new QualitySettings(store);
        check(settings.IsSimple && settings.Strictness == Strictness.Balanced && settings.MaxGuideRms == 1.5 && settings.MaxHaloRatio == 3 && settings.MinSignalWeightPercent == 33,
            "a new profile opens in Simple mode at the Balanced level");
        foreach (string name in LimitPresets.Names) {
            double tolerant = LimitPresets.Value(name, Strictness.Tolerant), balanced = LimitPresets.Value(name, Strictness.Balanced), strict = LimitPresets.Value(name, Strictness.Strict);
            check((tolerant > balanced && balanced >= strict) || (tolerant < balanced && balanced <= strict), $"{name} gets steadily stricter from Tolerant to Strict");
        }
        var raised = new List<string>(); settings.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        settings.Strictness = Strictness.Strict;
        check(settings.MaxHaloRatio == 2.2 && settings.HaloReviewRatio == 1.6 && settings.MaxStarSizeRatio == 1.7 && raised.Contains(nameof(settings.MaxHaloRatio)) && !raised.Contains(null),
            "a level changes every limit at once, tells the page, and does not restart the web page");
        check(settings.AdaptiveThresholdMode == AdaptiveThresholdMode.Off && settings.RejectStellarHalo && settings.BaselineWindow == 8, "Simple mode runs every check and offers no suggestions");

        settings.MaxHaloRatio = 2.8;
        check(settings.IsExpert && settings.MaxHaloRatio == 2.8 && settings.MaxStarSizeRatio == 1.7, "changing one limit moves to Expert and starts from the level in use");
        settings.IsSimple = true;
        check(settings.MaxHaloRatio == 2.2, "back in Simple mode the level applies again");
        settings.IsExpert = true;
        check(settings.MaxHaloRatio == 2.8 && new QualitySettings(store).MaxHaloRatio == 2.8, "own limits wait untouched in Expert, also after a restart");
        settings.CopyToExpert(Strictness.Tolerant);
        check(settings.IsExpert && settings.MaxHaloRatio == 5 && settings.MaxStarLossPercent == 50, "Expert can start again from any level");

        var upgraded = new InMemoryPluginOptionsAccessor(); upgraded.SetValueDouble(nameof(QualitySettings.MaxGuideRms), .857);
        check(new QualitySettings(upgraded) is { IsExpert: true, MaxGuideRms: .857 }, "a profile with its own limits keeps them after the update and opens in Expert");
        var switchedOff = new InMemoryPluginOptionsAccessor(); switchedOff.SetValueBoolean(nameof(QualitySettings.EnableGuideRms), false);
        check(new QualitySettings(switchedOff) is { IsExpert: true, EnableGuideRms: false }, "a profile with a check turned off keeps it off after the update");
        var untouched = new InMemoryPluginOptionsAccessor(); untouched.SetValueBoolean("Enabled", true); untouched.SetValueDouble(nameof(QualitySettings.MaxGuideRms), 1.5);
        check(new QualitySettings(untouched) is { IsSimple: true, Enabled: true }, "a profile that only stored the starting values opens in Simple");

        var wide = new QualitySettings(new InMemoryPluginOptionsAccessor()); wide.SetImageScale(5.7);
        check(Math.Abs(wide.MaxGuideRms - 5.7) < 1e-9 && wide.HardExcursionThreshold > 19, "with a short lens the guide limits follow the image pixels");
        wide.SetImageScale(.97);
        check(wide.MaxGuideRms == 1.5 && wide.ExcursionThreshold == 2, "with a long focal length the limits in arcseconds decide");

        var files = new QualitySettings(new InMemoryPluginOptionsAccessor());
        check(files.RejectedFileChoice == 0 && files.MonitorOnly, "a new profile touches no file");
        files.RejectedFileChoice = 1;
        check(!files.MonitorOnly && files.RejectedFileAction == RejectedFileAction.PrefixBad, "one choice sets both the switch and the action");
        files.RejectedFileChoice = 0; files.RejectedFileChoice = 2;
        check(!files.MonitorOnly && files.RejectedFileAction == RejectedFileAction.MoveToRejectedFolder && files.IsSimple, "the file choice does not leave Simple mode");

        // Cases that used to keep every frame of a night under review or provisional.
        var ready = new BaselineSnapshot { StarsReady = true, BackgroundReady = true, StarMedian = 1000, BackgroundMedian = 1000, StarSamples = 8, BackgroundSamples = 8 };
        ImageEvidence Clean(double worst = .3, int distorted = 0, double cornerTail = 0) => new() { Attempted = true, Available = true, Stars = 100, AxisRatio = 1.05, ElongatedFraction = 0,
            TailStrength = 0, DoublePeakStrength = 0, FwhmPixels = 3, RelativeFlux = 1, RelativeFluxUpperBound = 1.01, MatchedStars = 100, ReferenceFrames = 4,
            PhotometryState = PhotometryState.Reliable, PhotometryCoverageReliable = true, RegionalSignalUpperMinimum = 1.01, PhotometryRegionsMeasured = 5, PhotometryRegionsExpected = 5,
            ExtendedAttempted = true, ExtendedAvailable = true, GuideSearchCovered = true, VerifiedRegions = 5, CompromisedRegions = distorted, WorstRegionEccentricity = worst,
            Regions = Enumerable.Range(0, 5).Select(i => new StellarRegionEvidence { RegionId = i, ShapeAvailable = true, ShapeCompromised = i > 5 - 1 - distorted && i > 0,
                Eccentricity = i > 5 - 1 - distorted && i > 0 ? worst : .3, TailStrength = i > 5 - 1 - distorted && i > 0 ? cornerTail : 0, DoublePeakStrength = 0 }).ToArray() };
        FrameQualityResult Assess(ImageEvidence image, GuideExposureMetrics guide, bool expected = true, int stars = 1000, BaselineSnapshot baseline = null, QualitySettings with = null) =>
            new QualityEngine().Evaluate(new FrameQualityInput { StarCount = stars, BackgroundMedian = 1000, ExposureSeconds = 600, Baseline = baseline ?? ready, ImageEvidence = image,
                Guide = guide, GuideExpected = expected }, with ?? new QualitySettings(new InMemoryPluginOptionsAccessor()));
        check(Assess(Clean(), new GuideExposureMetrics(), expected: false).Status == FrameStatus.Accepted, "a mount that is not guided gets normal verdicts");
        check(Assess(Clean(), new GuideExposureMetrics()).ReviewReasons.Contains("GUIDE_DATA_UNAVAILABLE"), "a guided session that stops sending data is still reported");
        var noCount = Assess(Clean(), new GuideExposureMetrics(), expected: false, stars: -1, baseline: new BaselineSnapshot { BackgroundReady = true, BackgroundMedian = 1000, BackgroundSamples = 8 });
        check(noCount.Status == FrameStatus.Warning, "a missing star count is reported and never leaves the frame provisional for good");

        var spike = new GuideExposureMetrics { HasData = true, Samples = 200, RmsArcsec = .82, MaxExcursionArcsec = 6.3 };
        check(Assess(Clean(.64, 1), spike).GuideFalsePositive, "one slightly distorted corner is the optics and does not stop round stars from clearing a guide spike");
        check(Assess(Clean(.64, 2), spike).Status == FrameStatus.Rejected, "two distorted corners do not clear a guide spike");
        check(Assess(Clean(.72, 1), spike).Status == FrameStatus.Rejected, "a corner far over the limit does not clear a guide spike");
        check(Assess(Clean(.64, 1, .05), spike).Status == FrameStatus.Rejected, "a tail in the corner does not clear a guide spike");

        var calm = Enumerable.Range(1, 14).Select(i => new FrameQualityResult { FrameIndex = i, Status = FrameStatus.Accepted, OverallQuality = 95, ConfidenceScore = 85, Target = "M 31", Filter = "L",
            GuideRmsArcsec = .45, MaxGuideExcursionArcsec = 1.0, StarDeviationPercent = -1, BackgroundDeviationPercent = 1 }).ToArray();
        var expert = new QualitySettings(new InMemoryPluginOptionsAccessor()) { Mode = SettingsMode.Expert }; expert.SetImageScale(.97);
        var suggestion = new CalibrationSuggestionEngine().Evaluate(calm, expert);
        check(suggestion.Available && suggestion.SuggestedMaxGuideRms >= 1 && suggestion.SuggestedMaxStarLossPercent >= 25 && suggestion.SuggestedBackgroundIncreasePercent >= 20,
            "a very steady night never suggests limits tighter than the Strict level");

        // A lens without a focal length in the profile has no image scale; saving the best frames must still work.
        string file = Path.Combine(Path.GetTempPath(), $"qsm-no-scale-{Guid.NewGuid():N}.json");
        try {
            var key = new BaselineKey("M 31", "L", 300, 100, 1, 1, "Cam", 10, 0, 6000, 4000, 1, "East"); var time = new DateTime(2026, 12, 20, 20, 0, 0, DateTimeKind.Utc);
            new SignalWeightHistory(file).Record(key, time, 50, double.NaN);
            var saved = new SignalWeightHistory(file).Best(key, double.NaN, time.AddDays(1), 30);
            check(saved.Count == 1 && saved[0].Weight == 50 && saved[0].TimeUtc == time && saved[0].TimeUtc.Kind == DateTimeKind.Utc && double.IsNaN(saved[0].ArcsecPerPixel),
                "best frames are saved and read back when the image scale is unknown");
        } finally { File.Delete(file); }

        var twelve = new ushort[] { 0, 2047, 4095 }; var scaled = ImageEvidenceAnalyzer.To16Bit(twelve, 12);
        check(scaled[2] == 65535 && scaled[1] is > 32700 and < 32800, "a 12-bit camera reaches the same star and saturation levels as a 16-bit one");
        check(ReferenceEquals(ImageEvidenceAnalyzer.To16Bit(twelve, 16), twelve) && ImageEvidenceAnalyzer.To16Bit(new ushort[] { 100, 60000 }, 12)[1] == 60000, "values that are already 16-bit stay as they are");
    }
}
