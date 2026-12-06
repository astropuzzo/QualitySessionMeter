using NINA.Plugin.QualitySessionMeter.Core;
using NINA.Plugin.QualitySessionMeter.Models;
using NINA.Plugin.QualitySessionMeter.Settings;
using NINA.Plugin.QualitySessionMeter.Testing;

internal static class SignalToNoiseRegressionCheck {
    public static void Run(Action<bool,string> check) {
        var start = new DateTime(2026, 12, 5, 17, 16, 0, DateTimeKind.Utc);
        var east = new BaselineKey("IC 63", "SIOIII", 600, 100, 1, 1, "Cam", 51, 0, 6248, 4176, 2, "East");
        ImageEvidence Measured(double flux, double noise, bool available = true) => new() { Attempted = true, Available = available, Stars = 100, AxisRatio = 1.02,
            MedianFlux = flux, Regions = new[] { new StellarRegionEvidence { RegionId = 0, Noise = noise } } };
        ImageEvidence Compare(SignalToNoiseReferenceEngine engine, BaselineKey key, double minute, double flux, double noise = 20, bool available = true) =>
            engine.Compare(key, Measured(flux, noise, available), start.AddMinutes(minute));

        var engine = new SignalToNoiseReferenceEngine();
        var learning = Enumerable.Range(0, 4).Select(i => Compare(engine, east, i * 10, 20000)).ToArray();
        check(learning.All(e => !e.SignalToNoiseComparable) && learning[3].SignalToNoiseReferenceFrames == 3 && learning[3].SignalToNoise == 1000,
            "the first four frames only establish the session's best signal to noise");
        var half = Compare(engine, east, 40, 20000, 40);
        check(Math.Abs(half.SignalToNoiseRatio - .5) < 1e-9 && half.Detail.Contains("Signal to noise 50% of the session's best"), "twice the sky noise is half the signal to noise");
        check(!Compare(engine, east, 50, 0).SignalToNoiseComparable && !Compare(engine, east, 60, 20000, double.NaN).SignalToNoiseComparable
            && !Compare(engine, east, 70, 20000, 20, available: false).SignalToNoiseComparable, "a frame without star flux, sky noise or star analysis is not compared");
        check(Math.Abs(Compare(engine, east with { PierSide = "West" }, 80, 16000).SignalToNoiseRatio - .8) < 1e-9, "the session's best carries across a meridian flip");
        check(!Compare(engine, east with { ExposureSeconds = 300 }, 90, 10000).SignalToNoiseComparable, "another exposure time has its own best");
        var cloudy = new SignalToNoiseReferenceEngine(); ImageEvidence after = null;
        foreach (var (value, i) in new[] { 20000.0, 20000, 4000, 4000, 4000, 20000, 20000, 20000 }.Select((f, i) => (f, i))) after = Compare(cloudy, east, i * 10, value);
        check(Math.Abs(after.SignalToNoiseRatio - 1) < 1e-9, "cloudy frames cannot lower the session's best");

        // Median star flux and sky noise recorded on 2026-12-05, IC 63, as the target sank from 71 to 18 degrees.
        double[] flux = { 22253,22169,22227,22098,22263,22201,22215,22071,22115,22063,22173,22035,22101,21900,22327,22337,22071,21942,22125,21987,22321,21898,
            22211,21859,22078,22252,22000,21893,21434,21562,21216,21620,22286,21904,21256,21089,22006,21513,20070,24093,20559,20657,20232,20038,
            20293,19710,19623,19442,18927,18813,18459,18435,17904,18073,16825,17091,17479,17206,17147,16817,15944,15632,15261,14561,13929,13527 };
        double[] noise = { 23.98,23.98,23.92,24.18,24.57,23.72,23.33,23.13,23.06,22.67,22.28,22.47,22.28,22.41,21.75,21.62,21.88,21.49,21.23,21.36,21.56,21.69,
            21.49,21.49,21.16,21.03,21.82,21.43,22.28,22.28,22.54,22.02,21.75,21.88,22.15,22.54,21.36,22.02,23.59,23.19,23.19,23.06,23.00,22.93,
            22.80,23.59,23.85,24.31,23.85,24.37,24.90,24.64,24.90,24.64,27.00,26.47,26.93,26.73,26.21,26.54,26.73,26.67,27.26,28.37,29.35,30.07 };
        var settings = new QualitySettings(new InMemoryPluginOptionsAccessor()) { ImageEvidenceEnabled = true, MonitorOnly = true };
        check(settings.RejectLowSignalToNoise && settings.SignalToNoiseReviewPercent == 70 && settings.MinSignalToNoisePercent == 60,
            "by default low signal to noise is reviewed below 70% and rejected below 60% of the best");
        check(settings.SignalToNoiseExample == $"In a stack weighted by noise a frame at {.7:0%} of the best counts about as much as {.49:0%} of a best frame, one at {.6:0%} about as much as {.36:0%}.",
            "the options page says what the two limits mean for a stack");
        var night = new SignalToNoiseReferenceEngine(); int reviewed = 0, rejected = 0, firstReview = 0, firstReject = 0; double lowest = 1;
        for (int i = 0; i < flux.Length; i++) {
            var e = Compare(night, east, i * 10, flux[i], noise[i]);
            if (!e.SignalToNoiseComparable) continue;
            lowest = Math.Min(lowest, e.SignalToNoiseRatio);
            if (e.SignalToNoiseRatio * 100 < settings.MinSignalToNoisePercent && e.SignalToNoiseReferenceFrames >= SignalToNoiseReferenceEngine.MinimumRejectFrames) { rejected++; if (firstReject == 0) firstReject = i + 1; }
            else if (e.SignalToNoiseRatio * 100 < settings.SignalToNoiseReviewPercent) { reviewed++; if (firstReview == 0) firstReview = i + 1; }
        }
        check(reviewed == 6 && firstReview == 53 && rejected == 7 && firstReject == 55 && lowest < .44,
            $"the recorded night marks its low frames: review {reviewed} from frame {firstReview}, reject {rejected} from frame {firstReject}, lowest {lowest:0.00}");

        var baseline = new BaselineSnapshot { StarsReady = true, BackgroundReady = true, StarMedian = 1000, BackgroundMedian = 1000, StarSamples = 8, BackgroundSamples = 8 };
        ImageEvidence Evidence(double ratio, int frames = 20) => new() { Attempted = true, Available = true, Stars = 100, AxisRatio = 1.02, TailStrength = 0, DoublePeakStrength = 0,
            ElongatedFraction = 0, FwhmPixels = 3, SignalToNoise = 1000 * ratio, SignalToNoiseReference = 1000, SignalToNoiseRatio = ratio, SignalToNoiseReferenceFrames = frames,
            RelativeFlux = 1, RelativeFluxUpperBound = 1.01, MatchedStars = 100, ReferenceFrames = 4, PhotometryState = PhotometryState.Reliable,
            PhotometryCoverageReliable = true, RegionalSignalUpperMinimum = 1.01, PhotometryRegionsMeasured = 5, PhotometryRegionsExpected = 5 };
        FrameQualityResult Assess(double ratio, double altitude = double.NaN, int frames = 20) => new QualityEngine().Evaluate(new FrameQualityInput {
            StarCount = 1000, BackgroundMedian = 1000, ExposureSeconds = 600, Baseline = baseline, ImageEvidence = Evidence(ratio, frames), AltitudeDegrees = altitude,
            Guide = new GuideExposureMetrics { HasData = true, Samples = 60, RmsArcsec = .5, MaxExcursionArcsec = 1 } }, settings);
        var fine = Assess(.9);
        check(fine.Status == FrameStatus.Accepted && fine.OverallQuality > 90, "a frame near the session's best leaves the verdict alone");
        var review = Assess(.65, 25);
        check(review.Status == FrameStatus.Warning && review.ReviewReasons.SequenceEqual(new[] { "LOW_SIGNAL_TO_NOISE" })
            && review.DecisionSummary == $"Accepted for review: signal to noise {65}% of the best frames of this session, with the target at 25° altitude."
            && review.OverallQuality < fine.OverallQuality, "low signal to noise is kept for review, with the altitude stated");
        check(ExposureAssessment.CanTrainBaseline(review) && ExposureAssessment.CanTrainPhotometry(review), "low signal to noise does not freeze the session references");
        var rejectedFrame = Assess(.4, 19);
        check(rejectedFrame.Status == FrameStatus.Rejected && rejectedFrame.RejectReasons.SequenceEqual(new[] { "LOW_SIGNAL_TO_NOISE" })
            && rejectedFrame.DecisionSummary == $"Rejected: signal to noise {40}% of the best frames of this session (limit {60}%), with the target at 19° altitude.",
            "signal to noise below the limit rejects the frame and names the measurement");
        check(new[] { 4, 5, 6 }.All(n => Assess(.4, frames: n).Status == FrameStatus.Warning) && Assess(.4, frames: SignalToNoiseReferenceEngine.MinimumRejectFrames).Status == FrameStatus.Rejected,
            "a reference of fewer than seven frames marks low signal to noise for review and never rejects");
        settings.RejectLowSignalToNoise = false;
        check(Assess(.2).Status == FrameStatus.Warning && settings.SignalToNoiseExample.EndsWith("No frame is rejected for signal to noise."), "with rejection off low frames are only reviewed");
        settings.RejectLowSignalToNoise = true; settings.SignalToNoiseReviewPercent = 30;
        check(settings.SignalToNoiseReviewPercent == 60 && Assess(.55).Status == FrameStatus.Rejected && Assess(.65).Status == FrameStatus.Accepted, "review never starts below the rejection limit");
        settings.SignalToNoiseReviewPercent = 70;
        check(QualityVocabulary.ReasonLabel("LOW_SIGNAL_TO_NOISE") == "Signal to noise below the session's best" && QualityVocabulary.ChannelOf("LOW_SIGNAL_TO_NOISE") == QualityChannel.Transparency,
            "the signal-to-noise rule has a name and belongs to the transparency channel");
    }
}
