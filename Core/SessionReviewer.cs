using NINA.Plugin.QualitySessionMeter.Models;
using NINA.Plugin.QualitySessionMeter.Settings;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.QualitySessionMeter.Core;

/// <summary>Pixels of one saved frame and, when asked for, the star count and sky level N.I.N.A. would have measured.</summary>
public sealed record ReviewPixels(ushort[] Pixels, int Width, int Height, int StarCount = -1, double BackgroundMedian = double.NaN);

public interface IReviewPixelSource {
    Task<ReviewPixels> LoadAsync(string path, bool bayer, bool measure, CancellationToken token);
}

public sealed record ReviewProgress(int Done, int Total, string File);

/// <summary>One frame of a review: the verdict now and, when an earlier report covered it, the verdict then.</summary>
public sealed record ReviewedFrame(FrameQualityResult Result, string PreviousStatus, string PreviousVersion) {
    public bool HadPrevious => !string.IsNullOrEmpty(PreviousStatus);
    public bool Changed => HadPrevious && !string.Equals(PreviousStatus, Result.Status.ToString(), StringComparison.OrdinalIgnoreCase);
    public bool NewlyRejected => Changed && Result.Status == FrameStatus.Rejected;
    public bool Recovered => Changed && PreviousStatus.Equals("Rejected", StringComparison.OrdinalIgnoreCase) && Result.IsUsable;
    public string FileName => Path.GetFileName(Result.OriginalPath ?? "");
    public string PreviousLabel => HadPrevious && Enum.TryParse<FrameStatus>(PreviousStatus, true, out var status) ? QualityVocabulary.StatusLabel(status, false) : "";
    public string ChangeText => $"#{Result.FrameIndex}  {PreviousLabel} → {QualityVocabulary.StatusLabel(Result.Status, false)}  ·  {Result.DecisionSummary}";
}

public sealed class SessionReviewResult {
    public IReadOnlyList<ReviewedFrame> Frames { get; init; } = Array.Empty<ReviewedFrame>();
    public IReadOnlyList<string> Skipped { get; init; } = Array.Empty<string>();
    public string Folder { get; init; } = "";
    public string ReportFolder { get; init; } = "";
    public string ReportNote { get; init; } = "";
    public string PreviousVersions { get; init; } = "";
    public bool GuidingAssessed { get; init; }
    public bool Cancelled { get; init; }
    public string Problem { get; init; } = "";

    public int Count(FrameStatus status) => Frames.Count(f => f.Result.Status == status);
    public int Compared => Frames.Count(f => f.HadPrevious);
    public IReadOnlyList<ReviewedFrame> Changes => Frames.Where(f => f.Changed).ToArray();

    /// <summary>The outcome in plain sentences, one per line.</summary>
    public IReadOnlyList<string> Summary() {
        if (Problem.Length > 0) return new[] { Problem };
        var lines = new List<string>();
        if (Cancelled) lines.Add($"Review stopped after {Frames.Count} frames. No report was saved.");
        string verdicts = $"{Count(FrameStatus.Accepted)} accepted, {Count(FrameStatus.Warning)} to review, {Count(FrameStatus.Rejected)} rejected";
        if (Count(FrameStatus.Learning) > 0) verdicts += $", {Count(FrameStatus.Learning)} provisional";
        if (Count(FrameStatus.Error) > 0) verdicts += $", {Count(FrameStatus.Error)} not assessed";
        lines.Add($"{Frames.Count} frames reviewed: {verdicts}.");
        if (Compared > 0) {
            var changes = Changes;
            string version = PreviousVersions.Length > 0 ? $" from QSM {PreviousVersions}" : "";
            lines.Add(changes.Count == 0
                ? $"Same verdicts as the earlier report{version} for all {Compared} frames it covers."
                : $"Compared with the earlier report{version}: {changes.Count} of {Compared} verdicts changed. "
                  + $"{changes.Count(f => f.NewlyRejected)} would now be rejected, {changes.Count(f => f.Recovered)} would be recovered, "
                  + $"{changes.Count(f => !f.NewlyRejected && !f.Recovered)} changed between accepted and review.");
            if (Compared < Frames.Count) lines.Add($"{Frames.Count - Compared} frames were not in the earlier report.");
        } else lines.Add("No earlier QSM report was found for these frames, so this is a first assessment.");
        if (!GuidingAssessed) lines.Add("Guiding was not assessed: guide data is not stored in the image files and no earlier report covers every frame.");
        if (ReportNote.Length > 0) lines.Add(ReportNote);
        if (Skipped.Count > 0) lines.Add($"{Skipped.Count} files were skipped: {string.Join("; ", Skipped.Take(3))}{(Skipped.Count > 3 ? "; …" : "")}");
        return lines;
    }
}

/// <summary>
/// Re-runs the live decision path over the frames of a past night. Pixels come from the files; star
/// count, sky level and guiding come from the earlier report when there is one. No file is touched.
/// </summary>
public sealed class SessionReviewer {
    public const string ReviewFolder = "Reviews";
    private readonly SignalWeightHistory earlierNights;

    /// <param name="earlierNights">The saved best frames of each target, or null to compare within the reviewed night only.</param>
    public SessionReviewer(SignalWeightHistory earlierNights = null) => this.earlierNights = earlierNights;

    public static IReadOnlyList<string> FindImages(string folder) {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return Array.Empty<string>();
        return FileSearch.All(folder, "*")
            .Where(p => ImageHeaderReader.Extensions.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase))
            // The plugin's own folders hold reports, not frames.
            .Where(p => !p.Substring(folder.Length).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(part =>
                part.Equals(SessionPathResolver.FolderName, StringComparison.OrdinalIgnoreCase) || part.Equals("QSM", StringComparison.OrdinalIgnoreCase)))
            .ToArray();
    }

    public async Task<SessionReviewResult> RunAsync(string folder, IReviewPixelSource pixels, QualitySettings liveSettings,
        IProgress<ReviewProgress> progress = null, CancellationToken token = default, string reportRoot = null) {
        var skipped = new List<string>();
        var frames = new List<(string Path, ReviewHeader Header)>();
        foreach (string path in FindImages(folder)) {
            try {
                var header = ImageHeaderReader.Read(path);
                if (header.IsLight) frames.Add((path, header));
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException) {
                skipped.Add($"{Path.GetFileName(path)} (header unreadable)");
            }
        }
        if (frames.Count == 0) return new SessionReviewResult { Folder = folder, Skipped = skipped, Problem = "No LIGHT frames (FITS or XISF) were found in that folder." };
        frames = frames.OrderBy(f => f.Header.ExposureStartUtc).ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToList();

        var previous = PreviousSessionReport.Load(PreviousSessionReport.Find(folder));
        var settings = liveSettings.CreateReviewCopy();
        double scale = frames.Select(f => f.Header.ArcsecPerPixel / f.Header.BinX).FirstOrDefault(s => s > 0);
        if (scale > 0) settings.SetImageScale(scale);
        // Guide errors exist only in an earlier report. Without a report of every frame some would be judged on guiding and
        // others not, so it is all or none; a frame the guider sent nothing for is then reported as such, as it was live.
        var rows = frames.Select(f => previous.TryGetValue(PreviousSessionReport.Key(f.Path), out var row) ? row : null).ToArray();
        bool guiding = rows.All(row => row != null) && rows.Any(row => row.HasGuideData);
        var fields = new FieldNames();

        var engine = new QualityEngine(); var stellar = new StellarAnalysisPipeline(earlierNights); var baseline = new BaselineEngine();
        var review = new ReferenceReview(baseline, engine, stellar);
        var results = new List<FrameQualityResult>();
        var before = new Dictionary<int, PreviousFrame>();
        bool cancelled = false;
        for (int i = 0; i < frames.Count; i++) {
            if (token.IsCancellationRequested) { cancelled = true; break; }
            var (path, header) = frames[i];
            progress?.Report(new ReviewProgress(i, frames.Count, Path.GetFileName(path)));
            previous.TryGetValue(PreviousSessionReport.Key(path), out var row);
            ReviewPixels data;
            try {
                data = await pixels.LoadAsync(path, header.Bayer, row == null, token);
            } catch (OperationCanceledException) { cancelled = true; break; }
            catch (Exception ex) { skipped.Add($"{Path.GetFileName(path)} ({ex.Message})"); continue; }
            if (data?.Pixels == null) { skipped.Add($"{Path.GetFileName(path)} (no pixel data)"); continue; }

            FrameQualityResult result;
            try {
            result = await Task.Run(() => {
                var sample = ImageEvidenceAnalyzer.Capture(data.Pixels, data.Width, data.Height, header.Bayer, header.ArcsecPerPixel);
                int stars = row?.Stars ?? data.StarCount;
                double sky = row != null && double.IsFinite(row.Background) ? row.Background : data.BackgroundMedian;
                var time = header.ExposureStartUtc == default ? File.GetLastWriteTimeUtc(path) : header.ExposureStartUtc;
                var key = new BaselineKey(fields.Resolve(header.Target, header.RaDegrees, header.DecDegrees), header.Filter, header.ExposureSeconds, header.Gain, header.BinX, header.BinY, header.Camera,
                    header.Offset, row?.ReadoutModeIndex ?? -1, data.Width, data.Height, header.Bayer ? 2 : 1, header.PierSide);
                var guide = guiding && row.HasGuideData ? new GuideExposureMetrics { HasData = true, Samples = row.GuideSamples, RmsArcsec = row.GuideRms, MaxExcursionArcsec = row.GuidePeak,
                    MaxSustainedExcursionSeconds = double.IsFinite(row.GuideSustainedSeconds) ? row.GuideSustainedSeconds : 0 } : new GuideExposureMetrics();
                var snapshot = baseline.GetSnapshot(key, settings.MinimumLearningFrames, time);
                var image = stellar.Analyze(key, sample, guide, snapshot, stars, time, header.PierSide, settings);
                var input = new FrameQualityInput {
                    FrameIndex = results.Count + 1, TimestampUtc = time, OriginalPath = path, Target = header.Target, Filter = header.Filter,
                    ExposureSeconds = header.ExposureSeconds, Gain = header.Gain, BinX = header.BinX, BinY = header.BinY, Camera = header.Camera,
                    CameraOffset = key.CameraOffset, ReadoutModeIndex = key.ReadoutModeIndex, PierSide = header.PierSide, AltitudeDegrees = header.AltitudeDegrees,
                    ImageWidth = data.Width, ImageHeight = data.Height, StarCount = stars, BackgroundMedian = sky, Baseline = snapshot, Guide = guide, GuideExpected = guiding, ImageEvidence = image
                };
                var verdict = engine.Evaluate(input, settings);
                verdict.SourceKind = FrameSourceKind.Unknown;
                baseline.AddMeasurements(key, stars, sky, settings.BaselineWindow, time, ExposureAssessment.CanTrainStarCount(verdict), ExposureAssessment.CanTrainBackground(verdict));
                if (ExposureAssessment.CanTrainPhotometry(verdict))
                    stellar.AddReference(key, sample, image, verdict.Status == FrameStatus.Learning ? FrameStatus.Learning : FrameStatus.Accepted, time, header.PierSide, settings.BaselineWindow);
                results.Add(verdict);
                review.Record(key, input, verdict, ExposureAssessment.CanTrainBaseline(verdict));
                foreach (var revision in review.Review(key, verdict, results, settings)) {
                    int index = results.FindIndex(f => f.FrameIndex == revision.Result.FrameIndex);
                    if (index >= 0) results[index] = revision.Result;
                }
                return verdict;
            });
            } catch (Exception ex) { skipped.Add($"{Path.GetFileName(path)} (not analysed: {ex.Message})"); continue; }
            if (row != null) before[result.FrameIndex] = row;
        }
        progress?.Report(new ReviewProgress(results.Count, frames.Count, ""));

        var reviewed = results.Select(r => before.TryGetValue(r.FrameIndex, out var row)
            ? new ReviewedFrame(r, row.Status, row.Version) : new ReviewedFrame(r, "", "")).ToArray();
        string versions = string.Join(", ", before.Values.Select(r => r.Version).Where(v => v.Length > 0).Distinct());
        string folderOut = "", note = "";
        if (!cancelled && reviewed.Length > 0) {
            string root = reportRoot ?? Path.Combine(SessionPathResolver.Resolve(2, "", reviewed[0].Result.OriginalPath), ReviewFolder);
            // A read-only archive disk still gets its report, in the plugin's own local folder.
            var store = new SessionStore(directoryResolver: _ => root, fallbackDirectoryOverride: Path.Combine(SessionPathResolver.DefaultDirectory, ReviewFolder));
            await store.ImportAsync(results);
            folderOut = store.SessionFolder;
            if (store.StorageWarning.Length > 0) note = "The image folder cannot be written to, so the report is in " + folderOut + ".";
            // Stop no longer applies here: the frames are done and a half-written report helps nobody.
            await File.WriteAllTextAsync(Path.Combine(folderOut, "comparison.csv"), Comparison(reviewed), new UTF8Encoding(false));
        }
        return new SessionReviewResult { Folder = folder, Frames = reviewed, Skipped = skipped, ReportFolder = folderOut, ReportNote = note, PreviousVersions = versions, GuidingAssessed = guiding, Cancelled = cancelled };
    }

    private static string Comparison(IEnumerable<ReviewedFrame> frames) {
        static string Quote(string value) => "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";
        var text = new StringBuilder("Frame,File,TimestampUtc,Before,BeforeVersion,Now,Changed,RejectReasons,ReviewReasons,Summary\r\n");
        foreach (var f in frames) {
            var r = f.Result;
            text.Append(r.FrameIndex.ToString(CultureInfo.InvariantCulture)).Append(',').Append(Quote(f.FileName)).Append(',')
                .Append(r.TimestampUtc.ToString("O", CultureInfo.InvariantCulture)).Append(',').Append(f.PreviousStatus).Append(',').Append(Quote(f.PreviousVersion)).Append(',')
                .Append(r.Status).Append(',').Append(f.Changed ? "true" : "false").Append(',').Append(Quote(string.Join(";", r.RejectReasons))).Append(',')
                .Append(Quote(string.Join(";", r.ReviewReasons))).Append(',').Append(Quote(r.DecisionSummary)).Append("\r\n");
        }
        return text.ToString();
    }
}
