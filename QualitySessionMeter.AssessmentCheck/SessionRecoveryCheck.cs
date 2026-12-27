using NINA.Plugin.QualitySessionMeter.Core;
using NINA.Plugin.QualitySessionMeter.Models;
using NINA.Plugin.QualitySessionMeter.Settings;
using NINA.Plugin.QualitySessionMeter.Testing;

/// <summary>Sessions that used to get stuck, miss their first frames, or lose something on the way.</summary>
internal static class SessionRecoveryCheck {
    private static readonly DateTime Start = new(2026, 12, 7, 20, 0, 0, DateTimeKind.Utc);

    // Stars are measured for real by the photometry; only the pixels are skipped.
    private sealed class Night {
        private readonly BaselineEngine baseline = new(); private readonly QualityEngine engine = new(); private readonly StellarAnalysisPipeline stellar = new();
        private readonly ReferenceReview review; public readonly List<FrameQualityResult> Results = new();
        public readonly QualitySettings Settings = new(new InMemoryPluginOptionsAccessor());
        private readonly BaselineKey key = new("M 42", "L", 300, 100, 1, 1, "Cam", 10, 0, 512, 512, 1, "East");
        public Night() => review = new ReferenceReview(baseline, engine, stellar);
        public FrameQualityResult Add(double minute, Func<double, double, double> light = null, int stars = 1000, double sky = 1000, bool turned = false, double axis = 1.1, double halo = double.NaN, double fwhm = 3, double weight = double.NaN) {
            var time = Start.AddMinutes(minute);
            var places = new Random(5);
            var catalog = Enumerable.Range(0, 60).Select(_ => (X: 40 + places.NextDouble() * 430, Y: 40 + places.NextDouble() * 430, F: 8000 + places.NextDouble() * 9000)).Select(s => {
                double flux = s.F * (light?.Invoke(s.X, s.Y) ?? 1);
                return new StarObservation(turned ? 511 - s.X : s.X, turned ? 511 - s.Y : s.Y, flux, flux / 9, fwhm, 25);
            }).ToArray();
            var evidence = new ImageEvidence { Attempted = true, Available = true, Stars = 60, AxisRatio = axis, ElongatedFraction = 0, TailStrength = 0, DoublePeakStrength = 0, FwhmPixels = fwhm,
                Catalog = catalog, SampleWidth = 512, SampleHeight = 512, SourceWidth = 512, SourceHeight = 512, PierSide = "East", SignalWeight = weight,
                HaloMeasured = double.IsFinite(halo), HaloIndex = halo * .02, HaloInnerGlow = 10000, HaloOuterGlow = 200 * halo, HaloNoise = 20, HaloStarX = 100, HaloStarY = 100 };
            evidence = stellar.CompareReference(key, evidence, time, "East");
            var input = new FrameQualityInput { FrameIndex = Results.Count + 1, TimestampUtc = time, ExposureSeconds = 300, StarCount = stars, BackgroundMedian = sky,
                Baseline = baseline.GetSnapshot(key, 4, time), ImageEvidence = evidence, GuideExpected = false };
            var result = engine.Evaluate(input, Settings);
            baseline.AddMeasurements(key, stars, sky, 8, time, ExposureAssessment.CanTrainStarCount(result), ExposureAssessment.CanTrainBackground(result));
            if (ExposureAssessment.CanTrainPhotometry(result)) stellar.AddEvidenceReference(key, evidence, result.Status == FrameStatus.Learning ? FrameStatus.Learning : FrameStatus.Accepted, time, "East", 8);
            review.Record(key, input, result, true);
            Results.Add(result);
            foreach (var change in review.Review(key, result, Results, Settings)) Results[Results.FindIndex(f => f.FrameIndex == change.Result.FrameIndex)] = change.Result;
            return Results[^1];
        }
        public string Text => string.Join(" ", Results.Select(r => $"{r.FrameIndex}:{r.Status}[{string.Join(",", r.RejectReasons.Concat(r.ReviewReasons))}]"));
    }

    public static async Task Run(Action<bool, string> check) {
        var broken = new Night();
        double Corner(double x, double y) => x < 256 && y < 256 ? .55 : 1;
        for (int i = 0; i < 2; i++) broken.Add(i * 5, Corner);
        for (int i = 2; i < 10; i++) broken.Add(i * 5);
        check(broken.Results.Skip(6).All(r => r.Status == FrameStatus.Accepted), "broken cloud in the first two frames does not keep the session provisional: " + broken.Text);

        var flipped = new Night();
        for (int i = 0; i < 8; i++) flipped.Add(i * 5);
        for (int i = 8; i < 18; i++) flipped.Add(i * 5, turned: true);
        check(flipped.Results.Skip(8).All(r => r.IsUsable) && flipped.Results.Skip(13).All(r => r.Status == FrameStatus.Accepted), "a flip the mount does not report recovers after four frames: " + flipped.Text);
        check(flipped.Add(90, (_, _) => .4, 500, turned: true).Status == FrameStatus.Rejected, "cloud after the recovery is still caught");

        var veil = new Night();
        for (int i = 0; i < 8; i++) veil.Add(i * 5);
        for (int i = 8; i < 16; i++) veil.Add(i * 5, (x, y) => .55, 700);
        check(veil.Results.Skip(8).All(r => r.Status == FrameStatus.Rejected || !ExposureAssessment.CanTrainBaseline(r)), "steady cloud never becomes the reference: " + veil.Text);

        var moonrise = new Night();
        for (int i = 0; i < 30; i++) moonrise.Add(i * 5, stars: 1000 - i * 18, sky: 1000 + i * 40, axis: 1.22);
        check(moonrise.Results.All(r => r.IsUsable), "slightly long stars and a rising Moon do not freeze the levels: " + moonrise.Text);

        var early = new Night();
        early.Add(0, halo: 4.5, weight: 100); early.Add(5, halo: 1, weight: 100, fwhm: 7); early.Add(10, halo: 1, weight: 20);
        for (int i = 3; i < 9; i++) early.Add(i * 5, halo: 1, weight: 100);
        check(early.Results[0].RejectReasons.Contains("STELLAR_HALO") && early.Results[1].RejectReasons.Contains("STAR_SIZE_INCREASE") && early.Results[2].RejectReasons.Contains("LOW_SIGNAL_WEIGHT")
            && early.Results.Skip(3).All(r => r.Status == FrameStatus.Accepted), "halo, soft stars and low weight in the first frames are found once eight frames exist: " + early.Text);

        var visits = new Night();
        for (int i = 0; i < 5; i++) visits.Add(i * 5, stars: 700, sky: 1200);
        for (int i = 0; i < 6; i++) visits.Add(120 + i * 5, stars: 900, sky: 1000, light: (_, _) => 1.2);
        check(visits.Results.All(r => r.IsUsable && r.Status == FrameStatus.Accepted), "a second visit higher in the sky does not change the first one: " + visits.Text);

        var uncounted = new Night();
        for (int i = 0; i < 8; i++) uncounted.Add(i * 5, stars: 0);
        check(uncounted.Results.All(r => r.Status == FrameStatus.Warning), "a star detector that finds nothing where QSM sees stars never leaves frames provisional: " + uncounted.Text);

        var names = new FieldNames();
        string first = names.Resolve("", 40.1, 60.2), near = names.Resolve(" ", 40.4, 60.3), far = names.Resolve(null, 310, -20);
        check(first == near && far != first && names.Resolve("IC 63", 0, 0) == "IC 63" && names.Resolve("", double.NaN, 0) == "" && names.Resolve("", 359.9, 0) == names.Resolve("", .1, 0),
            "unnamed fields are told apart by where the telescope points");
        var history = new SignalWeightHistory();
        var unnamed = new BaselineKey(first, "L", 300, 100, 1, 1, "Cam"); history.Record(unnamed, Start, 50, 1);
        check(history.Best(unnamed, 1, Start.AddDays(1), 30).Count == 0 && history.Targets == 0, "frames without a target name are never compared between nights");

        string folder = Path.Combine(Path.GetTempPath(), "qsm-recovery-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try {
            string file = Path.Combine(folder, "history.json"); var key = new BaselineKey("M 42", "L", 300, 100, 1, 1, "Cam");
            var one = new SignalWeightHistory(file); var two = new SignalWeightHistory(file);
            one.Record(key, Start, 50, 1); var saved = File.GetLastWriteTimeUtc(file); two.Record(key, Start.AddMinutes(5), 60, 1); File.SetLastWriteTimeUtc(file, saved); one.Record(key, Start.AddMinutes(10), 70, 1);
            check(new SignalWeightHistory(file).Best(key, 1, Start.AddDays(1), 30).Count == 3, "two N.I.N.A. windows add to the saved nights without losing each other's frames");

            var store = new SessionStore(folder);
            FrameQualityResult Frame(int i) => new() { FrameIndex = i, TimestampUtc = Start.AddMinutes(i * 5), OriginalPath = $"f{i}.fits", Status = FrameStatus.Accepted, OverallQuality = 90 };
            await store.AppendAsync(Frame(1));
            string table = Path.Combine(store.SessionFolder, "frames.csv");
            using (new FileStream(table, FileMode.Open, FileAccess.Read, FileShare.None)) {
                bool failed = false; try { await store.AppendAsync(Frame(2)); } catch (IOException) { failed = true; }
                check(failed, "a locked table is reported");
            }
            await store.AppendAsync(Frame(3));
            check(File.ReadAllLines(table).Length == 4, "the row missed while the table was open elsewhere is written with the next frame");
        } finally { Directory.Delete(folder, true); }

        GuideExposureMetrics Guide(int from, int to) => GuideMetricsCalculator.Calculate(Enumerable.Range(from, to - from).Select(i => new GuideSample { TimestampUtc = Start.AddSeconds(i * 2), RaPixels = .3, DecPixels = 0, PixelScaleArcsecPerPixel = 1 }), Start, 300, 2);
        check(!Guide(0, 30).HasData && Guide(0, 100).HasData, "a guider that was silent for most of the exposure does not vouch for it");
    }
}
