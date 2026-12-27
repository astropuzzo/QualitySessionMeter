using NINA.Plugin.QualitySessionMeter.Core;
using NINA.Plugin.QualitySessionMeter.Models;
using NINA.Plugin.QualitySessionMeter.Settings;
using NINA.Plugin.QualitySessionMeter.Testing;
using System.IO;

internal static class SignalWeightRegressionCheck {
    public static void Run(Action<bool,string> check) {
        var start = new DateTime(2026, 12, 5, 17, 16, 0, DateTimeKind.Utc);
        var east = new BaselineKey("IC 63", "SIOIII", 600, 100, 1, 1, "Cam", 51, 0, 6248, 4176, 2, "East");
        ImageEvidence Measured(double flux, double noise, double fwhm, bool available = true) => new() { Attempted = true, Available = available, Stars = 100, AxisRatio = 1.02,
            MedianFlux = flux, FwhmPixels = fwhm, Regions = new[] { new StellarRegionEvidence { RegionId = 0, Noise = noise } } };
        ImageEvidence Compare(SignalWeightReferenceEngine engine, BaselineKey key, double minute, double flux, double noise = 20, bool available = true, double fwhm = 3,
            SignalWeightHistory nights = null, double scale = 1.0, double days = 30) =>
            engine.Compare(key, Measured(flux, noise, fwhm, available), start.AddMinutes(minute), nights, scale, days);

        var engine = new SignalWeightReferenceEngine();
        var learning = Enumerable.Range(0, 4).Select(i => Compare(engine, east, i * 10, 20000)).ToArray();
        check(learning.All(e => !e.SignalWeightComparable) && learning[3].SignalWeightReferenceFrames == 3 && Math.Abs(learning[3].SignalWeight - 1000.0 * 1000 / 9) < 1e-6,
            "the first four frames only establish the best signal weight, (signal to noise / star width)²");
        var noisy = Compare(engine, east, 40, 20000, 40);
        check(Math.Abs(noisy.SignalWeightRatio - .25) < 1e-9 && noisy.Detail.Contains("Signal weight 25% of the target's best"), "twice the sky noise is a quarter of the signal weight");
        check(Math.Abs(Compare(engine, east, 45, 20000, fwhm: 6).SignalWeightRatio - .25) < 1e-9, "stars twice as wide are a quarter of the signal weight");
        check(!Compare(engine, east, 50, 0).SignalWeightComparable && !Compare(engine, east, 60, 20000, double.NaN).SignalWeightComparable
            && !Compare(engine, east, 65, 20000, fwhm: double.NaN).SignalWeightComparable
            && !Compare(engine, east, 70, 20000, 20, available: false).SignalWeightComparable, "a frame without star flux, sky noise, star width or star analysis is not compared");
        check(Math.Abs(Compare(engine, east with { PierSide = "West" }, 80, 16000).SignalWeightRatio - .64) < 1e-9, "the best frames carry across a meridian flip");
        check(!Compare(engine, east with { ExposureSeconds = 300 }, 90, 10000).SignalWeightComparable, "another exposure time has its own best");
        var cloudy = new SignalWeightReferenceEngine(); ImageEvidence after = null;
        foreach (var (value, i) in new[] { 20000.0, 20000, 4000, 4000, 4000, 20000, 20000, 20000 }.Select((f, i) => (f, i))) after = Compare(cloudy, east, i * 10, value);
        check(Math.Abs(after.SignalWeightRatio - 1) < 1e-9, "cloudy frames cannot lower the best");

        // A whole night under a worse sky looks fine against itself and is caught against the target's good nights.
        var nights = new SignalWeightHistory();
        var good = new SignalWeightReferenceEngine();
        for (int i = 0; i < 10; i++) Compare(good, east, i * 10, 20000, nights: nights);
        var worse = new SignalWeightReferenceEngine(); var alone = new SignalWeightReferenceEngine();
        var nextNight = Enumerable.Range(0, 10).Select(i => Compare(worse, east, 24 * 60 + i * 10, 10000, nights: nights)).ToArray();
        var withoutHistory = Enumerable.Range(0, 10).Select(i => Compare(alone, east, 24 * 60 + i * 10, 10000)).ToArray();
        check(nextNight.All(e => Math.Abs(e.SignalWeightRatio - .25) < 1e-9 && e.SignalWeightReferenceFrames >= SignalWeightReferenceEngine.MinimumRejectFrames)
            && withoutHistory.Where(e => e.SignalWeightComparable).All(e => Math.Abs(e.SignalWeightRatio - 1) < 1e-9),
            "earlier nights of the target set the best from the first frame of a new night");
        check(!Compare(new SignalWeightReferenceEngine(), east, 48 * 60, 10000, nights: nights, scale: 2.0).SignalWeightComparable,
            "another image scale, as with another telescope, does not use the saved nights");
        check(!Compare(new SignalWeightReferenceEngine(), east with { Target = "M 31" }, 48 * 60, 10000, nights: nights).SignalWeightComparable,
            "another target does not use the saved nights");
        check(nights.Best(east, 1.0, start.AddDays(2), 30).Count == 14, "seven best frames are kept of each night");
        var again = Compare(new SignalWeightReferenceEngine(), east, 30, 20000, nights: nights);
        check(again.SignalWeightReferenceFrames == 3 + 7, "a frame checked again meets the earlier frames of its night and the other nights, never itself or what came after");
        check(!Compare(new SignalWeightReferenceEngine(), east, 40 * 24 * 60, 10000, nights: nights).SignalWeightComparable
            && Compare(new SignalWeightReferenceEngine(), east, 40 * 24 * 60 + 10, 10000, nights: nights, days: 60).SignalWeightReferenceFrames >= 14,
            "nights older than the chosen number of days are not compared");
        var forgotten = new SignalWeightHistory(); forgotten.Record(east, start, 50, 1.0); forgotten.Forget();
        check(forgotten.Best(east, 1.0, start, 365).Count == 0 && forgotten.Targets == 0, "forgetting earlier nights clears every target");
        string file = Path.Combine(Path.GetTempPath(), $"qsm-signal-weight-{Guid.NewGuid():N}.json");
        try {
            new SignalWeightHistory(file).Record(east, start, 50, 1.0);
            var reloaded = new SignalWeightHistory(file);
            check(reloaded.Best(east with { PierSide = "West", Camera = "Other name", CameraOffset = 10 }, 1.02, start.AddDays(1), 30).Count == 1,
                "the saved nights survive a restart and ignore the camera's name, offset and pier side");
            File.WriteAllText(file, "not json");
            check(new SignalWeightHistory(file).Best(east, 1.0, start.AddDays(1), 30).Count == 0, "an unreadable history file starts empty");
        } finally { File.Delete(file); }

        // Median star flux and sky noise recorded on 2026-12-05, IC 63, as the target sank from 71 to 18 degrees; star width held fixed.
        double[] flux = { 22253,22169,22227,22098,22263,22201,22215,22071,22115,22063,22173,22035,22101,21900,22327,22337,22071,21942,22125,21987,22321,21898,
            22211,21859,22078,22252,22000,21893,21434,21562,21216,21620,22286,21904,21256,21089,22006,21513,20070,24093,20559,20657,20232,20038,
            20293,19710,19623,19442,18927,18813,18459,18435,17904,18073,16825,17091,17479,17206,17147,16817,15944,15632,15261,14561,13929,13527 };
        double[] noise = { 23.98,23.98,23.92,24.18,24.57,23.72,23.33,23.13,23.06,22.67,22.28,22.47,22.28,22.41,21.75,21.62,21.88,21.49,21.23,21.36,21.56,21.69,
            21.49,21.49,21.16,21.03,21.82,21.43,22.28,22.28,22.54,22.02,21.75,21.88,22.15,22.54,21.36,22.02,23.59,23.19,23.19,23.06,23.00,22.93,
            22.80,23.59,23.85,24.31,23.85,24.37,24.90,24.64,24.90,24.64,27.00,26.47,26.93,26.73,26.21,26.54,26.73,26.67,27.26,28.37,29.35,30.07 };
        var settings = new QualitySettings(new InMemoryPluginOptionsAccessor()) { ImageEvidenceEnabled = true, MonitorOnly = true };
        check(settings.RejectLowSignalWeight && settings.SignalWeightReviewPercent == 45 && settings.MinSignalWeightPercent == 33 && settings.CompareSignalWithEarlierNights && settings.EarlierNightsDays == 30,
            "by default low signal weight is reviewed below 45% and rejected below 33% of the best, nights of the last 30 days included");
        check(settings.SignalWeightExample == $"A frame at {.45:0%} of the best adds to a weighted stack about {.45:0%} of what a best frame adds. Below {.33:0%} a frame is rejected.",
            "the options page says what the two limits mean for a stack");
        var night = new SignalWeightReferenceEngine(); int reviewed = 0, rejected = 0, firstReview = 0, firstReject = 0; double lowest = 1;
        for (int i = 0; i < flux.Length; i++) {
            var e = Compare(night, east, i * 10, flux[i], noise[i]);
            if (!e.SignalWeightComparable) continue;
            lowest = Math.Min(lowest, e.SignalWeightRatio);
            if (e.SignalWeightRatio * 100 < settings.MinSignalWeightPercent && e.SignalWeightReferenceFrames >= SignalWeightReferenceEngine.MinimumRejectFrames) { rejected++; if (firstReject == 0) firstReject = i + 1; }
            else if (e.SignalWeightRatio * 100 < settings.SignalWeightReviewPercent) { reviewed++; if (firstReview == 0) firstReview = i + 1; }
        }
        check(reviewed == 6 && firstReview == 55 && rejected == 6 && firstReject == 61 && lowest < .19,
            $"the recorded night marks its low frames: review {reviewed} from frame {firstReview}, reject {rejected} from frame {firstReject}, lowest {lowest:0.00}");

        var baseline = new BaselineSnapshot { StarsReady = true, BackgroundReady = true, StarMedian = 1000, BackgroundMedian = 1000, StarSamples = 8, BackgroundSamples = 8 };
        ImageEvidence Evidence(double ratio, int frames = 20) => new() { Attempted = true, Available = true, Stars = 100, AxisRatio = 1.02, TailStrength = 0, DoublePeakStrength = 0,
            ElongatedFraction = 0, FwhmPixels = 3, SignalWeight = 1000 * ratio, SignalWeightReference = 1000, SignalWeightRatio = ratio, SignalWeightReferenceFrames = frames,
            RelativeFlux = 1, RelativeFluxUpperBound = 1.01, MatchedStars = 100, ReferenceFrames = 4, PhotometryState = PhotometryState.Reliable,
            PhotometryCoverageReliable = true, RegionalSignalUpperMinimum = 1.01, PhotometryRegionsMeasured = 5, PhotometryRegionsExpected = 5 };
        FrameQualityResult Assess(double ratio, double altitude = double.NaN, int frames = 20) => new QualityEngine().Evaluate(new FrameQualityInput {
            StarCount = 1000, BackgroundMedian = 1000, ExposureSeconds = 600, Baseline = baseline, ImageEvidence = Evidence(ratio, frames), AltitudeDegrees = altitude,
            Guide = new GuideExposureMetrics { HasData = true, Samples = 60, RmsArcsec = .5, MaxExcursionArcsec = 1 } }, settings);
        var fine = Assess(.9);
        check(fine.Status == FrameStatus.Accepted && fine.OverallQuality > 90, "a frame near the best leaves the verdict alone");
        var review = Assess(.40, 25);
        check(review.Status == FrameStatus.Warning && review.ReviewReasons.SequenceEqual(new[] { "LOW_SIGNAL_WEIGHT" })
            && review.DecisionSummary == $"Accepted for review: signal weight {40}% of the best frames of this target, with the target at 25° altitude."
            && review.OverallQuality < fine.OverallQuality, "low signal weight is kept for review, with the altitude stated");
        check(ExposureAssessment.CanTrainBaseline(review) && ExposureAssessment.CanTrainPhotometry(review), "low signal weight does not freeze the session references");
        var rejectedFrame = Assess(.25, 19);
        check(rejectedFrame.Status == FrameStatus.Rejected && rejectedFrame.RejectReasons.SequenceEqual(new[] { "LOW_SIGNAL_WEIGHT" })
            && rejectedFrame.DecisionSummary == $"Rejected: signal weight {25}% of the best frames of this target (limit {33}%), with the target at 19° altitude.",
            "signal weight below the limit rejects the frame and names the measurement");
        check(new[] { 4, 5, 6 }.All(n => Assess(.25, frames: n).Status == FrameStatus.Warning) && Assess(.25, frames: SignalWeightReferenceEngine.MinimumRejectFrames).Status == FrameStatus.Rejected,
            "a reference of fewer than seven frames marks low signal weight for review and never rejects");
        settings.RejectLowSignalWeight = false;
        check(Assess(.2).Status == FrameStatus.Warning && settings.SignalWeightExample.EndsWith("No frame is rejected for signal weight."), "with rejection off low frames are only reviewed");
        settings.RejectLowSignalWeight = true; settings.SignalWeightReviewPercent = 30;
        check(settings.SignalWeightReviewPercent == 33 && Assess(.30).Status == FrameStatus.Rejected && Assess(.40).Status == FrameStatus.Accepted, "review never starts below the rejection limit");
        settings.SignalWeightReviewPercent = 45;
        check(QualityVocabulary.ReasonLabel("LOW_SIGNAL_WEIGHT") == "Signal weight below the target's best" && QualityVocabulary.ChannelOf("LOW_SIGNAL_WEIGHT") == QualityChannel.Transparency,
            "the signal weight rule has a name and belongs to the transparency channel");
    }
}
