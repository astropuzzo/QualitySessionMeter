using NINA.Plugin.QualitySessionMeter.Core;
using NINA.Plugin.QualitySessionMeter.Models;
using NINA.Plugin.QualitySessionMeter.Settings;
using NINA.Plugin.QualitySessionMeter.Testing;

internal static class HaloRegressionCheck {
    private const int Width = 1600, Height = 1200;

    // A saturated core with power-law wings, optionally inside a wide scattered-light glow.
    private static ushort[] Frame(double halo, params (int X, int Y, double Core)[] stars) {
        var pixels = new ushort[Width * Height]; var random = new Random(7);
        for (int y = 0; y < Height; y++) for (int x = 0; x < Width; x++) {
            double value = 1000 + random.NextDouble() * 30 - 15;
            foreach (var star in stars) {
                double r = Math.Sqrt((x - star.X) * (x - star.X) + (y - star.Y) * (y - star.Y));
                value += r < star.Core ? 65535 : 4e6 * Math.Pow(star.Core / 6, 2.5) * Math.Pow(r, -2.5) + halo * Math.Exp(-r / 120);
            }
            pixels[y * Width + x] = (ushort)Math.Clamp(value, 0, 65535);
        }
        return pixels;
    }

    public static void Run(Action<bool,string> check) {
        var clean = BrightStarGlowMeter.Measure(Frame(0, (800, 600, 6)), Width, Height, false);
        var hazy = BrightStarGlowMeter.Measure(Frame(400, (800, 600, 6)), Width, Height, false);
        check(clean.Length == 1 && Math.Abs(clean[0].X - 800) < 3 && Math.Abs(clean[0].Y - 600) < 3 && clean[0].InnerGlow > 1000 && clean[0].Index > 0 && clean[0].Index < .05,
            "the glow of a saturated star is measured at its position, far below its inner wing");
        check(hazy.Length == 1 && hazy[0].Index > 2 * clean[0].Index, "a wide scattered-light glow raises the halo index");
        var cells = BrightStarGlowMeter.Measure(Frame(0, (800, 600, 6)), Width, Height, true);
        check(cells.Length == 1 && Math.Abs(cells[0].Index / clean[0].Index - 1) < .25, "Bayer cell averages give the same index as single pixels");
        var two = BrightStarGlowMeter.Measure(Frame(0, (500, 500, 5), (1100, 700, 9)), Width, Height, false);
        check(two.Length == 2 && Math.Abs(two[0].X - 1100) < 3 && two[0].SaturatedSamples > two[1].SaturatedSamples, "stars are reported from the largest saturated core down");
        check(BrightStarGlowMeter.Measure(Frame(0, (30, 30, 6)), Width, Height, false).Length == 0, "a star whose rings mostly leave the frame is not measured");
        check(BrightStarGlowMeter.Measure(Frame(0), Width, Height, false).Length == 0, "a frame without a saturated star yields no halo measurement");
        check(BrightStarGlowMeter.Measure(Enumerable.Repeat((ushort)65535, Width * Height).ToArray(), Width, Height, false).Length == 0
            && BrightStarGlowMeter.Measure(new ushort[10], Width, Height, false).Length == 0, "overexposed and malformed frames are rejected safely");
        var captured = ImageEvidenceAnalyzer.Capture(Frame(400, (800, 600, 6)), Width, Height, false);
        check(captured.BrightStars.Length == 1 && captured.BrightStars[0].Index == hazy[0].Index, "capture records the bright-star glow of the whole frame");

        var start = new DateTime(2026, 12, 3, 18, 0, 0, DateTimeKind.Utc);
        var west = new BaselineKey("IC 63", "SIOIII", 600, 100, 1, 1, "Cam", 51, 0, 6248, 4176, 2, "West");
        var east = west with { PierSide = "East" };
        var noise = new[] { new BackgroundTileEvidence(0, .5, .5, 1000, 25, 1000) };
        ImageSample Sample(double index, double inner = 1300, double x = 1750, double y = 1600) => new(Array.Empty<float>(), 0, 0) {
            SourceWidth = 6248, SourceHeight = 4176, BackgroundGrid = noise,
            BrightStars = new[] { new BrightStarGlow(x, y, 120, inner, inner * index, 1000) } };
        ImageEvidence Compare(HaloReferenceEngine engine, BaselineKey key, int minute, ImageSample sample) => engine.Compare(key, sample, new ImageEvidence(), start.AddMinutes(minute));

        var engine = new HaloReferenceEngine();
        var learning = Enumerable.Range(0, 4).Select(i => Compare(engine, east, i * 10, Sample(.019))).ToArray();
        check(learning.All(e => e.HaloMeasured && !e.HaloComparable) && learning[3].HaloReferenceFrames == 3, "the first four frames only build the clean level");
        var steady = Compare(engine, east, 40, Sample(.020));
        check(steady.HaloComparable && Math.Abs(steady.HaloRatio - 1.05) < .02 && !steady.HaloSignificant && steady.Detail.Contains($"Bright-star glow {1.1:0.0}× clean level"),
            "a clean frame compares at about one times the clean level");
        var veil = Compare(engine, east, 50, Sample(.070));
        check(veil.HaloSignificant && Math.Abs(veil.HaloRatio - 3.7) < .1, "a halo is measured against the clean level of the same star");
        check(!Compare(engine, east, 60, Sample(.045, inner: 150)).HaloSignificant, "a faint star cannot report a halo from a ratio of noise");
        check(!Compare(engine, east, 70, Sample(.070, x: 4000, y: 900)).HaloComparable, "a different star starts its own clean level");
        check(Compare(engine, east, 80, Sample(.019, inner: 40)).HaloMeasured == false, "a glow below the sky noise is not a measurement");

        // Dew builds up slowly. A rolling reference would follow it; the clean level must not.
        var slow = new HaloReferenceEngine(); ImageEvidence last = null;
        for (int i = 0; i < 40; i++) last = Compare(slow, east, i * 5, Sample(.018 * Math.Pow(1.04, i)));
        check(last.HaloRatio > 3 && last.HaloSignificant, "a slow halo build-up is measured against the early clean frames");

        var flip = new HaloReferenceEngine();
        for (int i = 0; i < 6; i++) Compare(flip, west, i * 10, Sample(.016, x: 6248 - 1750, y: 4176 - 1600));
        var afterFlip = Compare(flip, east, 70, Sample(.049));
        check(afterFlip.HaloComparable && afterFlip.HaloRatio > 2.5, "the clean level follows the star across a meridian flip");
        check(!Compare(flip, east, 80 + 7 * 60, Sample(.049)).HaloComparable, "the clean level expires after six hours");

        // Measured 2026-12-03 on IC 63 with Gamma Cas in the field: glow index of files 0063 to 0122.
        double[] night = { .026,.026,.021,.018,.018,.020,.022, .049,.021,.019,.020,.020,.070,.048,.062,.071,.128,.177,.109,.145,.134,.072,.027,.020,.018,.019,.019,.018,.019,.019,
            .018,.018,.018,.018,.018,.018,.018,.018,.018,.018,.017,.017,.018,.018,.017,.018,.017,.017,.015,.012,.014,.016,.017,.016,.017,.015,.016,.012,.012,.012 };
        var field = new HaloReferenceEngine(); var flagged = new List<int>(); var severe = new List<int>();
        for (int i = 0; i < night.Length; i++) {
            bool flipped = i >= 7;
            var e = Compare(field, flipped ? east : west, i * 10, flipped ? Sample(night[i]) : Sample(night[i], x: 6248 - 1750, y: 4176 - 1600));
            if (e.HaloComparable && e.HaloSignificant && e.HaloRatio >= 2) flagged.Add(63 + i);
            if (e.HaloComparable && e.HaloSignificant && e.HaloRatio >= 4) severe.Add(63 + i);
        }
        check(flagged.SequenceEqual(new[] { 70, 75, 76, 77, 78, 79, 80, 81, 82, 83, 84 }), "the recorded night flags exactly its eleven halo frames: " + string.Join(",", flagged));
        check(severe.SequenceEqual(new[] { 79, 80, 81, 82, 83 }), "the recorded night rejects its five strongest halos: " + string.Join(",", severe));

        var settings = new QualitySettings(new InMemoryPluginOptionsAccessor()) { ImageEvidenceEnabled = true, MonitorOnly = true };
        var baseline = new BaselineSnapshot { StarsReady = true, BackgroundReady = true, StarMedian = 1000, BackgroundMedian = 1000, StarSamples = 8, BackgroundSamples = 8 };
        ImageEvidence Evidence(double ratio, bool significant = true) => new() { Attempted = true, Available = true, Stars = 100, AxisRatio = 1.02,
            TailStrength = 0, DoublePeakStrength = 0, ElongatedFraction = 0, RelativeFlux = 1, RelativeFluxUpperBound = 1.01, MatchedStars = 100, ReferenceFrames = 4,
            PhotometryState = PhotometryState.Reliable, PhotometryCoverageReliable = true, RegionalSignalUpperMinimum = 1.01, PhotometryRegionsMeasured = 5, PhotometryRegionsExpected = 5,
            HaloMeasured = true, HaloIndex = .019 * ratio, HaloReferenceIndex = .019, HaloRatio = ratio, HaloReferenceFrames = 12, HaloSignificant = significant };
        FrameQualityResult Assess(ImageEvidence image) => new QualityEngine().Evaluate(new FrameQualityInput {
            StarCount = 1000, BackgroundMedian = 1000, ExposureSeconds = 600, Baseline = baseline, ImageEvidence = image,
            Guide = new GuideExposureMetrics { HasData = true, Samples = 60, RmsArcsec = .5, MaxExcursionArcsec = 1 } }, settings);

        var none = Assess(Evidence(1.1, false));
        check(none.Status == FrameStatus.Accepted && none.OverallQuality > 95 && ExposureAssessment.CanTrainBaseline(none), "a clean glow leaves the verdict and the score untouched");
        var review = Assess(Evidence(2.6));
        check(review.Status == FrameStatus.Warning && review.ReviewReasons.Contains("STELLAR_HALO") && review.DecisionSummary.Contains($"halo around bright stars, {2.6:0.0}×")
            && review.OverallQuality < none.OverallQuality && review.ProbableCause == "Transparency",
            "a halo above twice the clean level is kept for review and lowers the quality score");
        check(!ExposureAssessment.CanTrainBaseline(review) && !ExposureAssessment.CanTrainPhotometry(review), "a halo frame never trains a reference");
        var young = Assess(Evidence(6.5) with { HaloReferenceFrames = HaloReferenceEngine.MinimumRejectFrames - 1 });
        check(young.Status == FrameStatus.Warning && young.ReviewReasons.Contains("STELLAR_HALO") && young.RejectReasons.Count == 0,
            "a clean level of fewer than seven frames marks a halo for review and never rejects");
        var rejected = Assess(Evidence(6.5));
        check(rejected.Status == FrameStatus.Rejected && rejected.RejectReasons.SequenceEqual(new[] { "STELLAR_HALO" })
            && rejected.DecisionSummary == $"Rejected: halo around bright stars, {6.5:0.0}× the clean level (limit {3.0:0.0}×)." && rejected.ConfidenceAgreement == 75,
            "a halo above the limit rejects the frame and names the measurement");
        check(Assess(Evidence(3.2)).ConfidenceThresholdSeparation < rejected.ConfidenceThresholdSeparation, "a halo just over the limit is weaker evidence than one far beyond it");
        check(Assess(Evidence(6.5, false)).Status == FrameStatus.Accepted, "a ratio without a significant glow never flags a frame");
        settings.MaxHaloRatio = 8;
        check(Assess(Evidence(6.5)).Status == FrameStatus.Warning && settings.MaxHaloRatio == 8, "the halo rejection limit is configurable");
        settings.MaxHaloRatio = 1; settings.RejectStellarHalo = false;
        check(settings.MaxHaloRatio == 1.5 && Assess(Evidence(9)).Status == FrameStatus.Warning, "with halo rejection off a strong halo is still reported for review");
        check(settings.HaloReviewRatio == 1.5, "halo review follows a lower rejection limit");
        settings.RejectStellarHalo = true; settings.MaxHaloRatio = 4;
        check(settings.HaloReviewRatio == 2 && LimitPresets.Balanced(nameof(settings.MaxHaloRatio)) == 3, "by default a halo is reviewed from 2 times and rejected from 3 times the normal glow");
        settings.HaloReviewRatio = 3.5;
        check(Assess(Evidence(3.2)).Status == FrameStatus.Accepted && Assess(Evidence(3.7)).ReviewReasons.Contains("STELLAR_HALO"), "the halo review limit is configurable");
        settings.HaloReviewRatio = 9;
        check(settings.HaloReviewRatio == 4, "halo review can never start above the rejection limit");
        settings.HaloReviewRatio = 2; settings.ImageEvidenceEnabled = false;
        check(Assess(Evidence(9)).Status == FrameStatus.Accepted, "disabled stellar analysis reports no halo");
        settings.ImageEvidenceEnabled = true;
        check(QualityVocabulary.ReasonLabel("STELLAR_HALO") == "Halo around bright stars" && QualityVocabulary.ChannelOf("STELLAR_HALO") == QualityChannel.Transparency,
            "the halo rule has a name and belongs to the transparency channel");
        check(Evidence(3.2).WithHaloDetail().WithHaloDetail().Detail.Split("Bright-star glow").Length == 2, "the glow sentence is added to the detail text once");

        var suggestion = new CalibrationSuggestion { Available = true, Context = "IC 63", SampleCount = 12, SuggestedMaxGuideRms = .86, SuggestedExcursionThreshold = 4,
            SuggestedHardExcursionThreshold = 8, SuggestedMaxStarLossPercent = 45, SuggestedBackgroundIncreasePercent = 24.4, SuggestedBackgroundDecreasePercent = 20 };
        check(!CalibrationSuggestionEngine.IsInEffect(suggestion, settings), "a suggestion that differs from the thresholds in use is offered");
        CalibrationSuggestionEngine.Apply(suggestion, settings);
        check(settings.MaxGuideRms == .86 && settings.ExcursionThreshold == 4 && settings.HardExcursionThreshold == 8 && settings.MaxStarLossPercent == 45
            && Math.Abs(settings.MaxBackgroundIncreasePercent - 24.4) < 1e-9, "applying a suggestion writes its thresholds");
        var applied = suggestion.AsApplied();
        check(CalibrationSuggestionEngine.IsInEffect(suggestion, settings) && applied.Applied && !applied.Available && applied.SuggestedMaxGuideRms == .86,
            "an applied suggestion is reported as in effect instead of being offered again");
        check(CalibrationSuggestionEngine.IsInEffect(suggestion with { SuggestedMaxGuideRms = .90 }, settings)
            && !CalibrationSuggestionEngine.IsInEffect(suggestion with { SuggestedMaxGuideRms = 1.2 }, settings),
            "a suggestion returns only when it moves a threshold by more than 15%");

        FrameQualityResult EventFrame(int index, FrameStatus status, string[] reject, string[] review) {
            var frame = new FrameQualityResult { FrameIndex = index, Status = status, TimestampUtc = start.AddMinutes(index * 10), RejectReasons = reject.ToList() };
            frame.ReviewReasons.AddRange(review);
            return frame;
        }
        var grouping = new EventGroupingEngine();
        grouping.Add(EventFrame(1, FrameStatus.Rejected, new[] { "HARD_GUIDE_EXCURSION" }, Array.Empty<string>()));
        grouping.Add(EventFrame(2, FrameStatus.Rejected, new[] { "HARD_GUIDE_EXCURSION", "SKY_SIGNAL_LOSS" }, Array.Empty<string>()));
        check(grouping.Events.Single().Type == SessionEventType.MixedConditions, "a guiding event joined by a frame that also lost signal becomes a mixed event");
        check(EventGroupingEngine.Classify(EventFrame(3, FrameStatus.Warning, Array.Empty<string>(), new[] { "SIGNAL_REFERENCE_UNAVAILABLE" })) == SessionEventType.AnalysisDataLoss
            && EventGroupingEngine.Classify(EventFrame(4, FrameStatus.Warning, Array.Empty<string>(), new[] { "STELLAR_HALO" })) == SessionEventType.CloudTransparency,
            "a missing reference is a data event and a halo is a transparency event");
    }
}
