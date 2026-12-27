using NINA.Core.Utility;
using NINA.Plugin.QualitySessionMeter.Models;
using NINA.Plugin.QualitySessionMeter.Settings;
using System;
using System.Collections.Generic;
using System.Linq;

namespace NINA.Plugin.QualitySessionMeter.Core;

/// <summary>Validates startup references and reconciles every dependent channel and verdict.</summary>
public sealed class ReferenceReview {
    private const int RetainedInputs = 2000;
    private sealed record SavedFrame(BaselineKey Key, FrameQualityInput Input);
    private sealed record Reviewed(FrameQualityResult Previous, FrameQualityResult Result, FrameQualityInput Input);
    private readonly BaselineEngine baseline;
    private readonly QualityEngine engine;
    private readonly StellarAnalysisPipeline stellar;
    private readonly Dictionary<int, SavedFrame> inputs = new();
    private readonly Dictionary<BaselineKey, List<int>> provisional = new();
    private readonly Dictionary<BaselineKey, List<int>> betterRuns = new();
    private readonly Dictionary<BaselineKey, List<int>> lostRuns = new();
    private readonly HashSet<int> firstFramesJudged = new();
    private readonly Dictionary<BaselineKey, ReferenceValidation.Reference> anchors = new();
    private readonly Dictionary<BaselineKey, DateTime> lastRecorded = new();

    public ReferenceReview(BaselineEngine baseline, QualityEngine engine, StellarAnalysisPipeline pipeline = null) {
        this.baseline = baseline;
        this.engine = engine;
        stellar = pipeline;
    }

    public void Record(BaselineKey key, FrameQualityInput input, FrameQualityResult result, bool couldTrain) {
        if (input.TimestampUtc != DateTime.MinValue) {
            if (lastRecorded.TryGetValue(key, out var previousTime) && input.TimestampUtc - previousTime > TimeSpan.FromHours(6)) {
                provisional.Remove(key); betterRuns.Remove(key); lostRuns.Remove(key); anchors.Remove(key);
                foreach (int index in inputs.Where(f => f.Value.Key.Equals(key)).Select(f => f.Key).ToArray()) inputs.Remove(index);
            }
            lastRecorded[key] = input.TimestampUtc;
        }
        // Eligibility is recomputed after revision; the old caller flag cannot authorize new training.
        inputs[result.FrameIndex] = new SavedFrame(key, input);
        if (inputs.Count > RetainedInputs) {
            int oldest = inputs.Keys.Min();
            inputs.Remove(oldest);
            foreach (var list in provisional.Values) list.Remove(oldest);
            foreach (var list in betterRuns.Values) list.Remove(oldest);
            foreach (var list in lostRuns.Values) list.Remove(oldest);
        }
        if (result.Status == FrameStatus.Learning) List(provisional, key).Add(result.FrameIndex);
    }

    public void Clear() { inputs.Clear(); provisional.Clear(); betterRuns.Clear(); lostRuns.Clear(); firstFramesJudged.Clear(); anchors.Clear(); lastRecorded.Clear(); }
    public int ProvisionalCount(BaselineKey key) => provisional.TryGetValue(key, out var ids) ? ids.Count : 0;

    public List<FrameReclassification> Review(BaselineKey key, FrameQualityResult latest, IReadOnlyList<FrameQualityResult> session, QualitySettings settings) {
        var changes = new Dictionary<int, FrameReclassification>();
        if (ProvisionalCount(key) > 0) {
            var snapshot = baseline.GetSnapshot(key, settings.MinimumLearningFrames);
            bool mature = (!settings.EnableStarCount || snapshot.StarsReady || !HasStarCounts(key)) && (!settings.EnableBackground || snapshot.BackgroundReady);
            if (mature) ValidateProvisional(key, session, settings, changes);
        }
        FrameQualityResult[] Effective() => session.Select(r => changes.TryGetValue(r.FrameIndex, out var change) ? change.Result : r).ToArray();
        RecoverLostReference(key, changes.TryGetValue(latest.FrameIndex, out var judged) ? judged.Result : latest, Effective(), settings, changes);
        JudgeFirstFrames(key, Effective(), settings, changes);
        var effective = Effective();
        var effectiveLatest = changes.TryGetValue(latest.FrameIndex, out var revision) ? revision.Result : latest;
        if (effectiveLatest.Status != FrameStatus.Error && effectiveLatest.Status != FrameStatus.Learning)
            ReviewBetterConditions(key, effectiveLatest, effective, settings, changes);
        return changes.Values.OrderBy(c => c.Result.FrameIndex).ToList();
    }

    private void ValidateProvisional(BaselineKey key, IReadOnlyList<FrameQualityResult> session, QualitySettings settings, Dictionary<int, FrameReclassification> changes) {
        var ids = List(provisional, key);
        var frames = Frames(session, ids);
        if (frames.Count == 0) { ids.Clear(); return; }
        var candidates = Candidates(frames);
        var selectedIds = ReferenceValidation.SelectReferenceCandidates(candidates, settings).Select(c => c.FrameIndex).ToHashSet();
        var reference = ReferenceValidation.Build(candidates, settings);
        if (reference.Samples < Math.Min(2, settings.MinimumLearningFrames)) return;

        DateTime epoch = frames.Max(f => f.TimestampUtc).AddTicks(1);
        // Recompare against a different population only when validation excluded a separated level.
        // Smooth startup trajectories keep their original chronological photometry.
        var comparison = selectedIds.Count < frames.Count ? frames.Where(f => selectedIds.Contains(f.FrameIndex)).ToArray() : null;
        var reviewed = frames.Select(f => Reevaluate(key, f, reference, epoch, settings, comparison)).ToArray();
        bool mature = (!settings.EnableStarCount || !HasStarCounts(key) || reviewed.Count(f => ExposureAssessment.CanTrainStarCount(f.Result)) >= settings.MinimumLearningFrames)
            && (!settings.EnableBackground || reviewed.Count(f => ExposureAssessment.CanTrainBackground(f.Result)) >= settings.MinimumLearningFrames);
        if (mature) {
            ids.Clear();
            // Anchor only an observed, newly eligible population; never a cloudy/clear midpoint.
            var vetted = reviewed.Where(f => ExposureAssessment.CanTrainStarCount(f.Result) && ExposureAssessment.CanTrainBackground(f.Result)).ToArray();
            anchors[key] = ReferenceValidation.Build(vetted.Select(f => Candidate(f.Input)).ToArray(), settings);
        }
        foreach (var frame in reviewed) {
            if (!mature && frame.Result.Status != FrameStatus.Rejected) {
                frame.Result.Status = FrameStatus.Learning;
                frame.Result.DecisionSummary = "Provisional: waiting for enough consistent reference frames.";
            }
            if (frame.Result.Status == FrameStatus.Rejected) ids.Remove(frame.Result.FrameIndex);
            AddChange(changes, frame.Previous, frame.Result);
        }
        Rebuild(key, reviewed, session, settings);
        Logger.Info($"QualitySessionMeter reviewed {reviewed.Length} provisional frames; reference validated={mature}.");
    }

    private void ReviewBetterConditions(BaselineKey key, FrameQualityResult latest, IReadOnlyList<FrameQualityResult> session, QualitySettings settings, Dictionary<int, FrameReclassification> changes) {
        if (!anchors.TryGetValue(key, out var anchor)) return;
        var run = List(betterRuns, key);
        if (!ReferenceValidation.ShowsBetterConditions(latest, anchor, settings)) { run.Clear(); return; }
        if (run.Count == 0) {
            var recent = inputs.Where(x => x.Value.Key.Equals(key) && x.Key <= latest.FrameIndex)
                .OrderBy(x => x.Key).TakeLast(6).Select(x => Candidate(x.Value.Input)).ToArray();
            if (!ReferenceValidation.IsUnexpectedImprovement(latest) || ReferenceValidation.FollowsGradualContinuation(recent)) return;
        }
        if (!run.Contains(latest.FrameIndex)) run.Add(latest.FrameIndex);
        if (run.Count < settings.MinimumLearningFrames) return;
        var runFrames = Frames(session, run);
        if (runFrames.Count < settings.MinimumLearningFrames) return;
        var reference = ReferenceValidation.Build(Candidates(runFrames), settings);
        if (reference.Samples < settings.MinimumLearningFrames) return;
        int firstRun = runFrames.Min(f => f.FrameIndex);
        var earlier = Frames(session, inputs.Where(x => x.Value.Key.Equals(key) && x.Key < firstRun).Select(x => x.Key));
        int protectedThrough = Math.Max(TrustedGradualEnd(earlier, settings), LastPauseEnd(earlier, runFrames[0]));
        DateTime epoch = runFrames.Max(f => f.TimestampUtc).AddTicks(1);
        var revisedRun = runFrames.Select(f => Reevaluate(key, f, reference, epoch, settings, runFrames)).ToArray();
        // A replacement is a persistent level, not an alternating signal population.
        // Cross-comparison must agree within 25% wherever photometry is available;
        // this only defers reference replacement and never rejects a saved image.
        bool unstableSignal = revisedRun.Any(f => f.Result.ImageEvidence.PhotometryAvailable
            && (f.Result.ImageEvidence.RelativeFlux < .8 || f.Result.ImageEvidence.RelativeFlux > 1.25
                || f.Result.ImageEvidence.Regions.Any(r => r.PhotometryAvailable && (r.RelativeFlux < .8 || r.RelativeFlux > 1.25))));
        if (unstableSignal
            || (settings.EnableStarCount && revisedRun.Count(f => ExposureAssessment.CanTrainStarCount(f.Result)) < settings.MinimumLearningFrames)
            || (settings.EnableBackground && revisedRun.Count(f => ExposureAssessment.CanTrainBackground(f.Result)) < settings.MinimumLearningFrames)) {
            // Evaluation is tentative: no baseline or recorded evidence changes until it qualifies.
            run.Clear();
            return;
        }
        // A later clearing does not measure how an earlier healthy trajectory looked at its own time.
        // Only the following unsettled population belongs to the replacement reference epoch.
        var affected = earlier.Where(f => f.FrameIndex > protectedThrough).ToArray();
        var reviewed = affected.Select(f => Reevaluate(key, f, reference, epoch, settings, runFrames)).Concat(revisedRun).ToArray();
        foreach (var frame in reviewed) AddChange(changes, frame.Previous, frame.Result);
        run.Clear();
        anchors[key] = reference;
        Rebuild(key, reviewed, session, settings, protectedThrough);
        Logger.Info($"QualitySessionMeter rebuilt a corroborated reference and reviewed {affected.Length} earlier frames.");
    }

    private Reviewed Reevaluate(BaselineKey key, FrameQualityResult previous, ReferenceValidation.Reference reference, DateTime epoch, QualitySettings settings,
        IReadOnlyList<FrameQualityResult> comparison = null) {
        var input = inputs[previous.FrameIndex].Input;
        var image = input.ImageEvidence ?? new ImageEvidence();
        if (stellar != null && settings.ImageEvidenceEnabled && comparison != null) {
            // Retrospective comparison is a level comparison, not a forecast into the future.
            // Equal reference times disable trend extrapolation. Excluding this frame prevents a
            // self-match from manufacturing good evidence in a sparse new population.
            var verifier = new StellarAnalysisPipeline();
            foreach (var frame in comparison.Where(f => f.FrameIndex != previous.FrameIndex)) {
                // These are tentative replacement candidates, not live training samples.
                // Old-reference transparency flags must not suppress their independent
                // cross-comparison. The revised population is vetted before Rebuild.
                if (frame.Status is FrameStatus.Rejected or FrameStatus.Error
                    || !frame.ImageEvidence.Available || frame.ImageEvidence.Compromised) continue;
                var evidence = inputs[frame.FrameIndex].Input.ImageEvidence;
                if (evidence == null) continue;
                verifier.AddEvidenceReference(key, evidence, frame.Status==FrameStatus.Learning?FrameStatus.Learning:FrameStatus.Accepted,
                    epoch, evidence.PierSide, settings.BaselineWindow);
            }
            image = verifier.CompareReference(key, image, epoch, image.PierSide).WithShapeVerdictFrom(image).WithHaloDetail().WithStarSizeDetail().WithSignalWeightDetail();
        }
        var revisedInput = input.WithBaseline(reference.ToSnapshot(input.TimestampUtc), image);
        return new Reviewed(previous, Judge(previous, revisedInput, settings), revisedInput);
    }

    /// <summary>A new verdict for a frame already recorded. What is not a measurement stays as it was at capture.</summary>
    private FrameQualityResult Judge(FrameQualityResult previous, FrameQualityInput input, QualitySettings settings) {
        var next = engine.Evaluate(input, settings);
        next.SourceKind = previous.SourceKind; next.SequenceTitle = previous.SequenceTitle;
        next.QsmControlled = previous.QsmControlled; next.FileActionEligible = previous.FileActionEligible;
        next.ProvenanceFrozen = previous.ProvenanceFrozen; next.QsmControlToken = previous.QsmControlToken;
        next.MonitorOnly = previous.MonitorOnly;
        next.FinalPath = previous.FinalPath;
        next.PredictiveWarning = previous.PredictiveWarning; next.PredictiveConfidence = previous.PredictiveConfidence;
        next.PredictiveChannel = previous.PredictiveChannel; next.PredictiveMessage = previous.PredictiveMessage;
        next.PredictiveFramesToThreshold = previous.PredictiveFramesToThreshold;
        next.EnvironmentAvailable = previous.EnvironmentAvailable; next.CloudCover = previous.CloudCover;
        next.Humidity = previous.Humidity; next.WindSpeed = previous.WindSpeed; next.WindGust = previous.WindGust;
        next.SkyQuality = previous.SkyQuality; next.AmbientTemperature = previous.AmbientTemperature;
        next.DewPoint = previous.DewPoint; next.EnvironmentalHint = previous.EnvironmentalHint;
        next.ReferenceRevised = true;
        return next;
    }

    private bool HasStarCounts(BaselineKey key) => inputs.Values.Any(f => f.Key.Equals(key) && f.Input.StarCount > 0);

    // After a pause the target stands elsewhere in the sky, so more stars than before the pause are not a clearing.
    private static int LastPauseEnd(IReadOnlyList<FrameQualityResult> earlier, FrameQualityResult next) {
        for (int i = earlier.Count - 1; i >= 0; i--) {
            var after = i + 1 < earlier.Count ? earlier[i + 1] : next;
            if ((after.TimestampUtc - earlier[i].TimestampUtc).TotalSeconds > Math.Max(1800, 3 * earlier[i].ExposureSeconds)) return earlier[i].FrameIndex;
        }
        return 0;
    }

    /// <summary>
    /// The reference can become useless: broken cloud in the first frames, a flip the mount did not report, a new framing.
    /// Every later frame then disagrees with it and none may replace it. When several frames in a row disagree with the
    /// reference but agree with each other, they are the reference.
    /// </summary>
    private void RecoverLostReference(BaselineKey key, FrameQualityResult latest, IReadOnlyList<FrameQualityResult> session, QualitySettings settings, Dictionary<int, FrameReclassification> changes) {
        if (stellar == null || !settings.ImageEvidenceEnabled) return;
        var run = List(lostRuns, key);
        // A frame ruined by guiding says nothing about the sky either way.
        if (latest.Status == FrameStatus.Rejected && latest.RejectReasons.All(r => r.Contains("GUIDE") || r == "STAR_SHAPE_CONFIRMED")) return;
        // More stars and a darker sky are a clearing, which also changes the verdict of the frames before it. That is handled apart.
        bool clearing = anchors.TryGetValue(key, out var anchor) && ReferenceValidation.ShowsBetterConditions(latest, anchor, settings);
        if (clearing || !DisagreesWithReferenceOnly(latest)) { run.Clear(); return; }
        if (!run.Contains(latest.FrameIndex)) run.Add(latest.FrameIndex);
        int needed = Math.Max(4, settings.MinimumLearningFrames);
        if (run.Count < needed) return;
        var frames = Frames(session, run);
        var reference = frames.Count < needed ? default : ReferenceValidation.Build(Candidates(frames), settings);
        DateTime epoch = frames.Count > 0 ? frames.Max(f => f.TimestampUtc).AddTicks(1) : default;
        var revised = reference.Samples < needed ? Array.Empty<Reviewed>() : frames.Select(f => Reevaluate(key, f, reference, epoch, settings, frames)).ToArray();
        static bool Agrees(ImageEvidence e) => e.PhotometryAvailable && !e.SpatialSignalInconsistent && e.RelativeFlux is >= .8 and <= 1.25
            && e.Regions.All(r => !r.PhotometryAvailable || r.RelativeFlux is >= .8 and <= 1.25);
        if (revised.Length < needed || revised.Any(r => !Agrees(r.Result.ImageEvidence) || (r.Result.StarCount > 0 && !ExposureAssessment.CanTrainStarCount(r.Result)))) {
            run.RemoveAt(0);
            return;
        }
        int first = frames[0].FrameIndex;
        var waiting = Frames(session, List(provisional, key).Where(i => i < first)).Select(f => Reevaluate(key, f, reference, epoch, settings, frames)).ToArray();
        var reviewed = waiting.Concat(revised).ToArray();
        foreach (var frame in reviewed) AddChange(changes, frame.Previous, frame.Result);
        List(provisional, key).RemoveAll(i => reviewed.Any(r => r.Result.FrameIndex == i));
        run.Clear();
        List(betterRuns, key).Clear();
        anchors[key] = reference;
        Rebuild(key, reviewed, session, settings, first - 1);
        Logger.Info($"QualitySessionMeter replaced a reference that {revised.Length} consistent frames disagreed with.");
    }

    private static bool DisagreesWithReferenceOnly(FrameQualityResult frame) {
        var image = frame.ImageEvidence;
        if (frame.Status == FrameStatus.Error || frame.RejectReasons.Count > 0 || !image.Available || image.Compromised || image.Catalog.Length < 20) return false;
        if (frame.ReviewReasons.Any(r => r is "STELLAR_HALO" or "TRANSPARENCY_CHANGE" or "COUNT_SIGNAL_MISMATCH" or "STAR_COUNT_DROP")) return false;
        // Uneven light with a real loss is a passing cloud, not a poor reference.
        return frame.ReviewReasons.Contains("SIGNAL_COMPARISON_FAILED")
            || (frame.ReviewReasons.Contains("SPATIAL_SIGNAL_VARIATION") && image.RelativeFlux >= .8 && image.RegionalSignalUpperMinimum >= .65);
    }

    /// <summary>
    /// The first seven frames had too few before them to be judged on width, halo and signal weight. With eight frames each of
    /// the first seven is judged against the other seven, so a halo at the start of the night does not slip through.
    /// </summary>
    private void JudgeFirstFrames(BaselineKey key, IReadOnlyList<FrameQualityResult> session, QualitySettings settings, Dictionary<int, FrameReclassification> changes) {
        if (!settings.ImageEvidenceEnabled) return;
        const int enough = StarSizeReferenceEngine.MinimumRejectFrames;
        var context = key with { PierSide = "" };
        var frames = new List<(int Index, SavedFrame Saved)>();
        // Back to the last six-hour pause, where the comparisons start again.
        foreach (var f in inputs.Where(f => (f.Value.Key with { PierSide = "" }).Equals(context)).OrderByDescending(f => f.Value.Input.TimestampUtc)) {
            if (frames.Count > 0 && frames[^1].Saved.Input.TimestampUtc - f.Value.Input.TimestampUtc > TimeSpan.FromHours(6)) break;
            frames.Add((f.Key, f.Value));
            if (frames.Count > enough + 1) return;
        }
        if (frames.Count != enough + 1) return;
        frames.Reverse();
        if (!firstFramesJudged.Add(frames[0].Index)) return;
        var results = session.ToDictionary(r => r.FrameIndex);
        var revised = new List<(BaselineKey Key, Reviewed Frame)>();
        foreach (var (index, saved) in frames.Take(enough)) {
            if (!results.TryGetValue(index, out var previous) || saved.Input.ImageEvidence is not { Available: true } image) continue;
            var others = frames.Where(f => f.Index != index && f.Saved.Input.ImageEvidence?.Available == true).Select(f => f.Saved).ToArray();
            var widths = others.Select(o => o.Input.ImageEvidence.FwhmPixels).Where(w => w > 0).ToArray();
            if (widths.Length >= StarSizeReferenceEngine.MinimumReferenceFrames && image.FwhmPixels > 0) {
                double sharpest = StarSizeReferenceEngine.Sharpest(widths);
                image = image with { StarSizeReference = sharpest, StarSizeRatio = image.FwhmPixels / sharpest, StarSizeReferenceFrames = widths.Length };
            }
            var weights = others.Select(o => o.Input.ImageEvidence.SignalWeight).Where(w => w > 0).ToArray();
            // Saved nights already gave some frames a better comparison than this one.
            if (weights.Length >= SignalWeightReferenceEngine.MinimumReferenceFrames && image.SignalWeight > 0 && image.SignalWeightReferenceFrames < enough) {
                double best = SignalWeightReferenceEngine.BestOf(weights);
                image = image with { SignalWeightReference = best, SignalWeightRatio = image.SignalWeight / best, SignalWeightReferenceFrames = weights.Length };
            }
            var glows = others.Where(o => string.Equals(o.Key.PierSide, saved.Key.PierSide, StringComparison.OrdinalIgnoreCase)).Select(o => o.Input.ImageEvidence)
                .Where(e => e.HaloMeasured && !e.Compromised && Math.Abs(e.HaloStarX - image.HaloStarX) < 200 && Math.Abs(e.HaloStarY - image.HaloStarY) < 200).ToArray();
            if (glows.Length >= HaloReferenceEngine.MinimumReferenceFrames && image.HaloMeasured) {
                double clean = HaloReferenceEngine.CleanLevel(glows.Select(e => e.HaloIndex));
                image = image with { HaloReferenceIndex = clean, HaloRatio = image.HaloIndex / clean, HaloReferenceFrames = glows.Length,
                    HaloSignificant = HaloReferenceEngine.IsSignificant(image.HaloInnerGlow, image.HaloOuterGlow, image.HaloNoise, clean) };
            }
            var input = saved.Input.WithBaseline(saved.Input.Baseline, image.WithHaloDetail().WithStarSizeDetail().WithSignalWeightDetail());
            var next = Judge(previous, input, settings);
            inputs[index] = saved with { Input = input };
            if (next.Status == previous.Status && next.RejectReasons.SequenceEqual(previous.RejectReasons) && next.ReviewReasons.SequenceEqual(previous.ReviewReasons)) continue;
            if (next.Status == FrameStatus.Rejected) List(provisional, saved.Key).Remove(index);
            AddChange(changes, previous, next);
            revised.Add((saved.Key, new Reviewed(previous, next, input)));
        }
        foreach (var group in revised.GroupBy(r => r.Key))
            Rebuild(group.Key, group.Select(r => r.Frame), session, settings);
    }

    private void SeedPhotometry(BaselineKey key, IEnumerable<FrameQualityResult> frames, QualitySettings settings) {
        if (stellar == null) return;
        stellar.ResetReferences(key);
        foreach (var frame in frames.OrderBy(f => f.TimestampUtc)) {
            if (!ExposureAssessment.CanTrainPhotometry(frame)) continue;
            var input = inputs[frame.FrameIndex].Input;
            stellar.AddEvidenceReference(key, input.ImageEvidence, frame.Status==FrameStatus.Learning?FrameStatus.Learning:FrameStatus.Accepted,
                input.TimestampUtc, input.ImageEvidence?.PierSide ?? "Unknown", settings.BaselineWindow);
        }
    }

    private void RestorePhotometry(BaselineKey key, IEnumerable<FrameQualityResult> frames, QualitySettings settings) => SeedPhotometry(key, frames, settings);

    private void Rebuild(BaselineKey key, IEnumerable<Reviewed> reviewed, IReadOnlyList<FrameQualityResult> session, QualitySettings settings, int trainingAfter = 0) {
        var revisions = reviewed.ToDictionary(f => f.Result.FrameIndex);
        foreach (var frame in revisions.Values) inputs[frame.Result.FrameIndex] = new SavedFrame(key, frame.Input);
        // A guide/shape rejection outside the provisional set can still supply valid background.
        // Rebuild each channel from the complete retained context, with its revised eligibility.
        var frames = session.Where(f => f.FrameIndex > trainingAfter && inputs.TryGetValue(f.FrameIndex, out var saved) && saved.Key.Equals(key))
            .Select(f => revisions.TryGetValue(f.FrameIndex, out var revision) ? revision.Result : f)
            .OrderBy(f => f.TimestampUtc).ThenBy(f => f.FrameIndex).ToArray();
        baseline.ReplaceMeasurements(key, frames.Select(f => (inputs[f.FrameIndex].Input.StarCount, inputs[f.FrameIndex].Input.BackgroundMedian,
            inputs[f.FrameIndex].Input.TimestampUtc, ExposureAssessment.CanTrainStarCount(f), ExposureAssessment.CanTrainBackground(f))), settings.BaselineWindow);
        RestorePhotometry(key, frames, settings);
    }

    private int TrustedGradualEnd(IReadOnlyList<FrameQualityResult> frames, QualitySettings settings) {
        int minimum = Math.Max(8, settings.MinimumLearningFrames);
        var contiguous = new List<ReferenceValidation.Candidate>();
        int end = 0;
        foreach (var frame in frames) {
            if (!frame.IsUsable || !ExposureAssessment.CanTrainBaseline(frame)) { contiguous.Clear(); continue; }
            contiguous.Add(Candidate(inputs[frame.FrameIndex].Input));
            if (contiguous.Count > minimum) contiguous.RemoveAt(0);
            if (contiguous.Count == minimum && ReferenceValidation.HasGradualReferenceTrajectory(contiguous)) end = frame.FrameIndex;
        }
        return end;
    }

    private List<FrameQualityResult> Frames(IReadOnlyList<FrameQualityResult> session, IEnumerable<int> ids) {
        var wanted = ids.ToHashSet();
        return session.Where(r => wanted.Contains(r.FrameIndex) && inputs.ContainsKey(r.FrameIndex)).OrderBy(r => r.TimestampUtc).ThenBy(r => r.FrameIndex).ToList();
    }
    private ReferenceValidation.Candidate[] Candidates(IEnumerable<FrameQualityResult> frames) => frames.Select(f => Candidate(inputs[f.FrameIndex].Input)).ToArray();
    private static ReferenceValidation.Candidate Candidate(FrameQualityInput input) => new(input.FrameIndex, input.StarCount, input.BackgroundMedian, input.TimestampUtc);
    private static void AddChange(Dictionary<int, FrameReclassification> changes, FrameQualityResult previous, FrameQualityResult next) {
        var original = changes.TryGetValue(previous.FrameIndex, out var existing) ? existing.Previous : previous;
        changes[previous.FrameIndex] = new FrameReclassification(original, next);
    }
    private static List<int> List(Dictionary<BaselineKey, List<int>> map, BaselineKey key) {
        if (!map.TryGetValue(key, out var list)) map[key] = list = new List<int>();
        return list;
    }
}
