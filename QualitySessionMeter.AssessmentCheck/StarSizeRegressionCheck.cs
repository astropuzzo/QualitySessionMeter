using NINA.Plugin.QualitySessionMeter.Core;
using NINA.Plugin.QualitySessionMeter.Models;
using NINA.Plugin.QualitySessionMeter.Settings;
using NINA.Plugin.QualitySessionMeter.Testing;

internal static class StarSizeRegressionCheck {
    public static void Run(Action<bool,string> check) {
        var start = new DateTime(2026, 12, 3, 18, 0, 0, DateTimeKind.Utc);
        var east = new BaselineKey("IC 63", "SIOIII", 600, 100, 1, 1, "Cam", 51, 0, 6248, 4176, 2, "East");
        ImageEvidence Shape(double fwhm, bool available = true) => new() { Attempted = true, Available = available, Stars = 100, AxisRatio = 1.02,
            TailStrength = 0, DoublePeakStrength = 0, ElongatedFraction = 0, FwhmPixels = fwhm };
        ImageEvidence Compare(StarSizeReferenceEngine engine, BaselineKey key, double minute, double fwhm, bool available = true) =>
            engine.Compare(key, Shape(fwhm, available), start.AddMinutes(minute));

        var engine = new StarSizeReferenceEngine();
        var learning = Enumerable.Range(0, 4).Select(i => Compare(engine, east, i * 10, 3.0)).ToArray();
        check(learning.All(e => !e.StarSizeComparable) && learning[3].StarSizeReferenceFrames == 3, "the first four frames only establish the session's sharpness");
        var sharp = Compare(engine, east, 40, 3.1);
        check(sharp.StarSizeComparable && Math.Abs(sharp.StarSizeRatio - 3.1 / 3.0) < 1e-9 && sharp.Detail.Contains($"Star width {3.1 / 3.0:0.00} times the session's sharpest"),
            "a sharp frame compares at about one times the session's sharpest");
        check(Math.Abs(Compare(engine, east, 50, 5.4).StarSizeRatio - 1.8) < 1e-9, "wide stars are measured against the sharpest frames");
        check(!Compare(engine, east, 60, 9, available: false).StarSizeComparable && Math.Abs(Compare(engine, east, 70, 3.0).StarSizeRatio - 1) < 1e-9,
            "a frame without a complete shape measurement is neither compared nor remembered");
        check(Math.Abs(Compare(engine, east with { PierSide = "West" }, 80, 4.5).StarSizeRatio - 1.5) < 1e-9, "the sharpness of the session carries across a meridian flip");
        check(!Compare(engine, east with { Filter = "L" }, 90, 6).StarSizeComparable, "another filter has its own sharpness");
        check(!Compare(engine, east, 100 + 7 * 60, 6).StarSizeComparable, "a pause of six hours starts a new session");

        // A target that sinks for eleven hours: the early sharp frames must still be the reference at dawn.
        var night = new StarSizeReferenceEngine(); ImageEvidence last = null;
        for (int i = 0; i < 66; i++) last = Compare(night, east, i * 10, i < 20 ? 3.0 : 3.0 + 3.6 * (i - 20) / 45);
        check(last.StarSizeRatio > 2 && last.StarSizeReferenceFrames == 65, "the sharpest frames stay the reference for the whole night");

        var settings = new QualitySettings(new InMemoryPluginOptionsAccessor()) { ImageEvidenceEnabled = true, MonitorOnly = true };
        check(settings.RejectWideStars && settings.MaxStarSizeRatio == 2.0 && ExposureAssessment.StarSizeReviewRatio(settings) == 1.5,
            "by default wide stars are reviewed from 1.5 times and rejected from 2.0 times the sharpest");
        check(settings.StarSizeExample == $"Example with your values: if the sharpest stars of the night are {3.0:0.0} px wide, a frame is marked for review from {4.5:0.0} px and rejected from {6.0:0.0} px.",
            "the options page turns the two limits into pixels");
        var raised = new List<string>(); settings.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        settings.RejectWideStars = false;
        check(settings.StarSizeExample.EndsWith("No frame is rejected for star width.") && raised.Contains(nameof(QualitySettings.StarSizeExample)),
            "the example follows the settings as they change");
        settings.RejectWideStars = true;

        // Star widths recorded on 2026-12-03, IC 63, as the target sank from 71 to 19 degrees.
        double[] recorded = { 2.80,2.87,2.97,2.74,3.09,3.26,3.79,3.72,3.78,4.01,3.44,3.44,3.77,3.76,3.71,3.65,3.75,3.50,4.20,4.31,4.00,4.42,5.11,4.90,4.95,5.08,5.17,4.86,4.99,5.04,
            5.82,5.46,5.48,5.50,6.19,5.24,5.88,5.54,6.15,6.02,6.30,6.44,5.67,6.26,6.58,6.29,5.81,6.44,6.30,6.18,5.88,5.95,5.95,6.78,6.91,7.77,6.66,6.75,6.84,7.21 };
        var field = new StarSizeReferenceEngine(); int reviewed = 0, rejected = 0, firstReview = 0, firstReject = 0;
        for (int i = 0; i < recorded.Length; i++) {
            var e = Compare(field, east, i * 10, recorded[i]);
            if (!e.StarSizeComparable) continue;
            if (e.StarSizeRatio >= settings.MaxStarSizeRatio) { rejected++; if (firstReject == 0) firstReject = i + 1; }
            else if (e.StarSizeRatio >= ExposureAssessment.StarSizeReviewRatio(settings)) { reviewed++; if (firstReview == 0) firstReview = i + 1; }
        }
        check(firstReview == 20 && firstReject == 31 && reviewed == 16 && rejected == 24,
            $"the recorded night keeps its first hours and separates the low-altitude frames: review {reviewed} from frame {firstReview}, reject {rejected} from frame {firstReject}");

        var baseline = new BaselineSnapshot { StarsReady = true, BackgroundReady = true, StarMedian = 1000, BackgroundMedian = 1000, StarSamples = 8, BackgroundSamples = 8 };
        ImageEvidence Evidence(double ratio) => new() { Attempted = true, Available = true, Stars = 100, AxisRatio = 1.02, TailStrength = 0, DoublePeakStrength = 0,
            ElongatedFraction = 0, FwhmPixels = 3 * ratio, StarSizeReference = 3, StarSizeRatio = ratio, StarSizeReferenceFrames = 20,
            RelativeFlux = 1, RelativeFluxUpperBound = 1.01, MatchedStars = 100, ReferenceFrames = 4, PhotometryState = PhotometryState.Reliable,
            PhotometryCoverageReliable = true, RegionalSignalUpperMinimum = 1.01, PhotometryRegionsMeasured = 5, PhotometryRegionsExpected = 5 };
        FrameQualityResult Assess(double ratio, double altitude = double.NaN, GuideExposureMetrics guide = null) => new QualityEngine().Evaluate(new FrameQualityInput {
            StarCount = 1000, BackgroundMedian = 1000, ExposureSeconds = 600, Baseline = baseline, ImageEvidence = Evidence(ratio), AltitudeDegrees = altitude,
            Guide = guide ?? new GuideExposureMetrics { HasData = true, Samples = 60, RmsArcsec = .5, MaxExcursionArcsec = 1 } }, settings);

        var fine = Assess(1.2);
        check(fine.Status == FrameStatus.Accepted && fine.OverallQuality > 90, "stars a little wider than the sharpest leave the verdict alone");
        var review = Assess(1.6, 34);
        check(review.Status == FrameStatus.Warning && review.ReviewReasons.SequenceEqual(new[] { "STAR_SIZE_INCREASE" })
            && review.DecisionSummary == $"Accepted for review: stars {1.6:0.00} times as wide as the sharpest frames of this session, with the target at 34° altitude."
            && review.ProbableCause == "Star shape" && review.OverallQuality < fine.OverallQuality,
            "wide stars are kept for review, with the target's altitude stated");
        check(ExposureAssessment.CanTrainBaseline(review) && ExposureAssessment.CanTrainPhotometry(review), "wide stars do not freeze the session references");
        check(Assess(1.6).DecisionSummary == $"Accepted for review: stars {1.6:0.00} times as wide as the sharpest frames of this session.", "without a mount altitude the verdict states only the width");
        var rejected2 = Assess(2.3, 22);
        check(rejected2.Status == FrameStatus.Rejected && rejected2.RejectReasons.SequenceEqual(new[] { "STAR_SIZE_INCREASE" })
            && rejected2.DecisionSummary == $"Rejected: stars {2.3:0.00} times as wide as the sharpest frames of this session (limit {2.0:0.0#}), with the target at 22° altitude."
            && rejected2.ConfidenceAgreement == 75 && rejected2.AltitudeDegrees == 22,
            "stars beyond the limit reject the frame and name the measurement");
        FrameQualityResult Young(int frames) => new QualityEngine().Evaluate(new FrameQualityInput {
            StarCount = 1000, BackgroundMedian = 1000, ExposureSeconds = 600, Baseline = baseline, ImageEvidence = Evidence(2.3) with { StarSizeReferenceFrames = frames },
            Guide = new GuideExposureMetrics { HasData = true, Samples = 60, RmsArcsec = .5, MaxExcursionArcsec = 1 } }, settings);
        check(new[] { 4, 5, 6 }.All(n => Young(n).Status == FrameStatus.Warning && Young(n).ReviewReasons.SequenceEqual(new[] { "STAR_SIZE_INCREASE" }))
            && Young(StarSizeReferenceEngine.MinimumRejectFrames).Status == FrameStatus.Rejected,
            "a reference of fewer than seven frames marks wide stars for review and never rejects");
        var lucky = new StarSizeReferenceEngine(); ImageEvidence fifth = null;
        foreach (var (width, i) in new[] { 3.0, 3.0, 1.5, 3.0, 3.0 }.Select((width, i) => (width, i))) fifth = Compare(lucky, east, i * 10, width);
        check(Math.Abs(fifth.StarSizeRatio - 1) < 1e-9, "one falsely sharp frame among the first four does not become the session's sharpness");
        check(Assess(2.05).ConfidenceThresholdSeparation < rejected2.ConfidenceThresholdSeparation, "stars just over the limit are weaker evidence than stars far beyond it");
        var cleared = Assess(1.7, 40, new GuideExposureMetrics { HasData = true, Samples = 60, RmsArcsec = .8, MaxExcursionArcsec = 5.5 });
        check(cleared.Status == FrameStatus.Warning && cleared.ReviewReasons.Contains("STAR_SIZE_INCREASE") && cleared.DecisionSummary.Contains("as wide as the sharpest"),
            "round but wide stars report their width rather than only a cleared guiding flag");
        settings.MaxStarSizeRatio = 3; settings.StarSizeReviewRatio = 2;
        check(Assess(2.3).Status == FrameStatus.Warning && Assess(1.6).Status == FrameStatus.Accepted, "both limits are configurable");
        settings.StarSizeReviewRatio = 3.5;
        check(settings.StarSizeReviewRatio == 3 && !Assess(2.9).ReviewReasons.Contains("STAR_SIZE_INCREASE") && Assess(3.1).Status == FrameStatus.Rejected,
            "review can never start above the rejection limit");
        settings.MaxStarSizeRatio = 9; settings.RejectWideStars = false;
        check(settings.MaxStarSizeRatio == 4 && Assess(5).Status == FrameStatus.Warning, "with rejection off very wide stars are still reported for review");
        settings.MaxStarSizeRatio = 2.0; settings.StarSizeReviewRatio = 1.5; settings.RejectWideStars = true; settings.ImageEvidenceEnabled = false;
        check(Assess(3).Status == FrameStatus.Accepted, "disabled stellar analysis reports no star size");
        settings.ImageEvidenceEnabled = true;
        check(QualityVocabulary.ReasonLabel("STAR_SIZE_INCREASE") == "Stars wider than the session's sharpest" && QualityVocabulary.ChannelOf("STAR_SIZE_INCREASE") == QualityChannel.StarShape,
            "the star-size rule has a name and belongs to the star-shape channel");

        // The halo clean level is a session reference too: a long night must not forget its clean start.
        var halo = new HaloReferenceEngine(); ImageEvidence glow = null;
        var noise = new[] { new BackgroundTileEvidence(0, .5, .5, 1000, 25, 1000) };
        for (int i = 0; i < 60; i++) glow = halo.Compare(east, new ImageSample(Array.Empty<float>(), 0, 0) { SourceWidth = 6248, SourceHeight = 4176, BackgroundGrid = noise,
            BrightStars = new[] { new BrightStarGlow(1750, 1600, 120, 1300, 1300 * (i < 20 ? .018 : .018 * Math.Pow(1.03, i - 20)), 1000) } }, new ImageEvidence(), start.AddMinutes(i * 10));
        check(glow.HaloReferenceFrames == 59 && glow.HaloRatio > 3, "a halo that builds up over ten hours is still measured against the clean start");

        // 800 mm and 3.76 µm pixels, the setup of the recorded IC 63 nights.
        check(Math.Abs(GuideScale.ArcsecPerPixel(800, 3.76) - 206.264806 * 3.76 / 800) < 1e-12, "one image pixel is 206.265 times the pixel size over the focal length");
        var limits = GuideScale.Limits(800, 3.76, .89, 4, 8);
        check(limits.Contains($"covers {0.969:0.00} arcseconds") && limits.Contains($"guide RMS {0.89:0.##}″ is about {0.9:0.0} px") && limits.Contains($"about {8.3:0.0} px"),
            "the guiding limits are shown in pixels of the user's images");
        check(GuideScale.Limits(0, 3.76, .89, 4, 8) == GuideScale.MissingSetup && GuideScale.Limits(800, double.NaN, .89, 4, 8) == GuideScale.MissingSetup
            && GuideScale.Caps(0, 3.76, 2.5, 4, 8) == "", "without focal length or pixel size the page says where to enter them");
    }
}
