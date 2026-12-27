using NINA.Plugin.QualitySessionMeter.Core;
using NINA.Plugin.QualitySessionMeter.Models;
using NINA.Plugin.QualitySessionMeter.Settings;
using NINA.Plugin.QualitySessionMeter.Testing;
using System.Globalization;
using System.IO;
using System.Text;

internal static class SessionReviewRegressionCheck {
    private static void WriteFits(string path, string type, DateTime start, string side = "East", double altitude = 60) {
        var cards = new List<string> {
            "SIMPLE  =                    T", "BITPIX  =                   16", "NAXIS   =                    2", "NAXIS1  =                    2", "NAXIS2  =                    2",
            $"IMAGETYP= '{type}'", "EXPOSURE=                600.0 / [s] Exposure duration", $"DATE-OBS= '{start:yyyy-MM-ddTHH:mm:ss.fff}' / Time of observation (UTC)",
            "XBINNING=                    1", "YBINNING=                    1", "GAIN    =                  100", "OFFSET  =                   51",
            "XPIXSZ  =                 3.76", "INSTRUME= 'Test Cam'", "FOCALLEN=                800.0", $"CENTALT = {altitude.ToString("0.0", CultureInfo.InvariantCulture),20}",
            $"PIERSIDE= '{side}'", "FILTER  = 'L'", "OBJECT  = 'O''Neil 7'           / Name of the object", "END" };
        var bytes = new byte[2880 * 2];
        Array.Fill(bytes, (byte)' ', 0, 2880);
        for (int i = 0; i < cards.Count; i++) Encoding.ASCII.GetBytes(cards[i].PadRight(80)[..80]).CopyTo(bytes, i * 80);
        File.WriteAllBytes(path, bytes);
    }

    private static void WriteXisf(string path, DateTime start) {
        string xml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><xisf version=\"1.0\"><Image geometry=\"2:2:1\">"
            + "<FITSKeyword name=\"IMAGETYP\" value=\"'LIGHT'\" comment=\"\"/><FITSKeyword name=\"OBJECT\" value=\"'M 31'\" comment=\"\"/>"
            + "<FITSKeyword name=\"FILTER\" value=\"'Ha'\" comment=\"\"/><FITSKeyword name=\"EXPTIME\" value=\"300\" comment=\"\"/>"
            + $"<FITSKeyword name=\"DATE-OBS\" value=\"'{start:yyyy-MM-ddTHH:mm:ss}'\" comment=\"\"/><FITSKeyword name=\"BAYERPAT\" value=\"'RGGB'\" comment=\"\"/>"
            + "</Image></xisf>";
        var body = Encoding.UTF8.GetBytes(xml);
        using var stream = File.Create(path);
        stream.Write(Encoding.ASCII.GetBytes("XISF0100")); stream.Write(BitConverter.GetBytes(body.Length)); stream.Write(new byte[4]); stream.Write(body);
    }

    // Stars on a grid; a wider sigma stands for a low target or a drifted focus.
    private sealed class FakePixels : IReviewPixelSource {
        public Func<string, double> Sigma = _ => 1.4;
        public string Failing = "";
        public readonly List<(string File, bool Measure)> Calls = new();
        public Task<ReviewPixels> LoadAsync(string path, bool bayer, bool measure, CancellationToken token) {
            token.ThrowIfCancellationRequested();
            string name = Path.GetFileName(path);
            Calls.Add((name, measure));
            if (name == Failing) throw new IOException("unreadable test file");
            const int w = 512; double sigma = Sigma(name); var pixels = new ushort[w * w]; var random = new Random(name.Aggregate(17, (seed, c) => seed * 31 + c) & 0xffff);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = (ushort)(1000 + random.Next(-15, 16));
            for (int y = 45; y < 480; y += 48) for (int x = 45; x < 480; x += 48)
                for (int dy = -15; dy <= 15; dy++) for (int dx = -15; dx <= 15; dx++)
                    pixels[(y + dy) * w + x + dx] += (ushort)(6000 * Math.Exp(-0.5 * (dx * dx + dy * dy) / (sigma * sigma)));
            return Task.FromResult(new ReviewPixels(pixels, w, w, measure ? 1000 : -1, measure ? 1000 : double.NaN));
        }
    }

    public static async Task Run(Action<bool,string> check) {
        string root = Path.Combine(Path.GetTempPath(), "qsm-review-" + Guid.NewGuid().ToString("N"));
        try {
            string night = Path.Combine(root, "2026-12-03"), lights = Path.Combine(night, "LIGHT", "L");
            Directory.CreateDirectory(lights);
            var start = new DateTime(2026, 12, 3, 18, 0, 0, DateTimeKind.Utc);
            string Name(int i) => $"2026-12-03_IC 63_L_600s_{i:0000}.fits";
            for (int i = 0; i < 12; i++) WriteFits(Path.Combine(lights, (i == 10 ? "BAD_" : "") + Name(i)), "LIGHT", start.AddMinutes(10 * i), i < 5 ? "West" : "East", 70 - 4 * i);
            WriteFits(Path.Combine(night, "flat_0001.fits"), "FLAT", start);
            WriteXisf(Path.Combine(root, "sample.xisf"), start);

            var header = ImageHeaderReader.Read(Path.Combine(lights, Name(6)));
            check(header.IsLight && header.Target == "O'Neil 7" && header.Filter == "L" && header.ExposureSeconds == 600 && header.Gain == 100 && header.Offset == 51
                && header.Camera == "Test Cam" && header.PierSide == "East" && header.AltitudeDegrees == 46 && header.ExposureStartUtc == start.AddMinutes(60)
                && Math.Abs(header.ArcsecPerPixel - 0.9694) < .001 && !header.Bayer, "a FITS header gives the acquisition context of a saved frame");
            var xisf = ImageHeaderReader.Read(Path.Combine(root, "sample.xisf"));
            check(xisf.IsLight && xisf.Target == "M 31" && xisf.Filter == "Ha" && xisf.ExposureSeconds == 300 && xisf.Bayer && xisf.ExposureStartUtc == start,
                "an XISF header is read through its FITS keywords");
            check(!ImageHeaderReader.Read(Path.Combine(night, "flat_0001.fits")).IsLight, "calibration frames are recognised and left out");

            var live = new QualitySettings(new InMemoryPluginOptionsAccessor()) { ImageEvidenceEnabled = true, MonitorOnly = false };
            var pixels = new FakePixels();
            var progress = new List<ReviewProgress>();
            var first = await new SessionReviewer().RunAsync(night, pixels, live, new SynchronousProgress(progress.Add));
            check(first.Frames.Count == 12 && first.Compared == 0 && !first.GuidingAssessed && pixels.Calls.All(c => c.Measure) && pixels.Calls.Count == 12,
                "a night without an earlier report is assessed from scratch, with star count and sky measured from the files");
            check(first.Frames.Select(f => f.Result.TimestampUtc).SequenceEqual(first.Frames.Select(f => f.Result.TimestampUtc).Order())
                && first.Frames[10].FileName.StartsWith("BAD_") && first.Frames.All(f => f.Result.Status is FrameStatus.Accepted or FrameStatus.Warning),
                "frames are reviewed in the order they were taken, and a clean night is kept: " + string.Join(",", first.Frames.Select(f => f.Result.Status)));
            check(first.Summary().Any(l => l.StartsWith("12 frames reviewed")) && first.Summary().Any(l => l.Contains("first assessment")) && first.Summary().Any(l => l.StartsWith("Guiding was not assessed")),
                "the summary says what was reviewed and what could not be");
            check(first.ReportFolder.StartsWith(Path.Combine(night, "QualitySessionMeter", "Reviews")) && File.Exists(Path.Combine(first.ReportFolder, "report.html"))
                && File.ReadAllLines(Path.Combine(first.ReportFolder, "frames.csv")).Length == 13 && File.ReadAllLines(Path.Combine(first.ReportFolder, "comparison.csv")).Length == 13,
                "the review writes its own report beside the images, under Reviews");
            check(progress.Count == 13 && progress[0].Done == 0 && progress[^1].Done == 12 && progress[^1].Total == 12, "progress is reported frame by frame");
            check(!live.MonitorOnly && live.EnableGuideRms && first.Frames.All(f => f.Result.MonitorOnly), "a review never touches a file and never changes the live settings");
            check(File.Exists(Path.Combine(lights, "BAD_" + Name(10))) && Directory.GetFiles(lights).Length == 12, "no image file is renamed, moved or added");

            // The report QSM wrote that night, on another computer, when everything was accepted.
            string old = Path.Combine(night, "QualitySessionMeter", "2026-12-03_19-00-00_000");
            Directory.CreateDirectory(old);
            var csv = new StringBuilder("Frame,Filename,Status,RejectReasons,AssessmentVersion,Stars,Background,GuideSamples,GuideRMS,MaxGuideExcursion,SustainedExcursionSeconds,ReadoutModeIndex\r\n");
            for (int i = 0; i < 12; i++) csv.Append($"{i + 1},\"C:\\Users\\other\\Pictures\\2026-12-03\\LIGHT\\L\\{Name(i)}\",Accepted,\"\",\"1.4.3.2\",1000,1000,60,{(i == 6 ? "0.9" : "0.5")},1.2,0,0\r\n");
            File.WriteAllText(Path.Combine(old, "frames.csv"), csv.ToString());

            pixels = new FakePixels { Sigma = name => name.EndsWith("0010.fits") || name.EndsWith("0011.fits") ? 3.4 : 1.4 };
            var second = await new SessionReviewer().RunAsync(lights, pixels, live);
            var widths = second.Frames.Select(f => f.Result.ImageEvidence.StarSizeRatio).ToArray();
            check(second.Compared == 12 && second.GuidingAssessed && second.PreviousVersions == "1.4.3.2" && pixels.Calls.All(c => !c.Measure),
                "an earlier report is found above the image folder and supplies star count, sky and guiding");
            check(second.Frames[6].Result.GuideRmsArcsec == .9 && second.Frames[0].Result.StarCount == 1000 && second.Frames[10].HadPrevious,
                "recorded inputs are matched by file name, across computers and through the BAD_ prefix");
            check(second.Frames[10].NewlyRejected && second.Frames[11].NewlyRejected && second.Changes.Count == 2 && second.Frames[10].Result.RejectReasons.Contains("STAR_SIZE_INCREASE"),
                "the review reports the frames today's checks would reject: ratios " + string.Join(" ", widths.Select(v => v.ToString("0.0", CultureInfo.InvariantCulture))));
            check(second.Summary().Any(l => l.Contains("2 of 12 verdicts changed") && l.Contains("2 would now be rejected") && l.Contains("QSM 1.4.3.2")),
                "the summary compares the new verdicts with the earlier report");
            check(second.Changes[0].ChangeText.StartsWith("#11  ACCEPTED → REJECTED") && File.ReadAllText(Path.Combine(second.ReportFolder, "comparison.csv")).Contains(",Accepted,\"1.4.3.2\",Rejected,true,"),
                "each changed frame is listed with its verdict before and now");

            var third = await new SessionReviewer().RunAsync(lights, new FakePixels(), live);
            check(third.Compared == 12 && third.PreviousVersions == "1.4.3.2" && third.Changes.Count == 0 && third.Summary().Any(l => l.StartsWith("Same verdicts")),
                "an earlier review is never mistaken for the original report");

            var failing = new FakePixels { Failing = Name(5) };
            var partial = await new SessionReviewer().RunAsync(lights, failing, live);
            check(partial.Frames.Count == 11 && partial.Skipped.Count == 1 && partial.Skipped[0].Contains(Name(5)) && partial.Summary().Any(l => l.StartsWith("1 files were skipped")),
                "a file that cannot be loaded is skipped and named, and the rest is reviewed");

            using var cancel = new CancellationTokenSource();
            var stopped = await new SessionReviewer().RunAsync(lights, new FakePixels(), live, new SynchronousProgress(p => { if (p.Done == 3) cancel.Cancel(); }), cancel.Token);
            check(stopped.Cancelled && stopped.Frames.Count == 3 && stopped.ReportFolder == "" && stopped.Summary()[0].StartsWith("Review stopped after 3 frames"),
                "a cancelled review stops at once and saves nothing");

            var empty = await new SessionReviewer().RunAsync(Path.Combine(root, "missing"), new FakePixels(), live);
            check(empty.Frames.Count == 0 && empty.Summary().Single().StartsWith("No LIGHT frames"), "an empty or missing folder is reported plainly");
        } finally {
            if (Directory.Exists(root) && Path.GetFullPath(root).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)) Directory.Delete(root, true);
        }
    }

    private sealed class SynchronousProgress : IProgress<ReviewProgress> {
        private readonly Action<ReviewProgress> report;
        public SynchronousProgress(Action<ReviewProgress> report) => this.report = report;
        public void Report(ReviewProgress value) => report(value);
    }
}
