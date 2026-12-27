using NINA.Core.Utility;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Model;
using NINA.Image.ImageAnalysis;
using NINA.Plugin.QualitySessionMeter.Models;
using NINA.Plugin.QualitySessionMeter.Settings;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.Mediator;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.QualitySessionMeter.Core;

public sealed class QualitySessionRuntime : IDisposable {
    private readonly IProfileService profileService;
    private readonly IImageSaveMediator imageSaveMediator;
    private readonly ISequenceMediator sequenceMediator;
    private readonly QualitySettings settings;
    private readonly BaselineEngine baseline = new();
    private readonly StellarAnalysisPipeline stellarAnalysis = new(SignalWeightHistory.Shared);
    private readonly GuideCollector guideCollector;
    private readonly QualityEngine qualityEngine = new();
    private readonly ReferenceReview referenceReview;
    private readonly RejectedFileService rejectedFileService = new();
    private readonly CalibrationSuggestionEngine calibrationEngine = new();
    private readonly PredictiveDegradationEngine predictiveEngine = new();
    private readonly EnvironmentalCorrelationService environmentalService = new();
    private readonly SessionStore sessionStore;
    public string SessionStorageError { get; private set; } = "";
    private readonly SemaphoreSlim processingLock = new(1, 1);
    private readonly object controlSync = new();
    private readonly Dictionary<string, DateTime> controlTokens = new(StringComparer.Ordinal);
    private readonly FieldNames fieldNames = new();
    private readonly HashSet<string> reservedControlTokens = new(StringComparer.Ordinal);
    private readonly object sourceSync = new();
    private readonly List<PendingFrameSource> pendingSources = new();
    private readonly HashSet<string> ignoredCalibrationContexts = new(StringComparer.OrdinalIgnoreCase);
    private IWeatherDataMediator weatherDataMediator;
    private int frameIndex;
    private int waitingFrames;
    private bool disposed;
    private CalibrationSuggestion currentCalibrationSuggestion = new();

    public event EventHandler<FrameQualityResult> FrameProcessed;
    public event EventHandler<FrameQualityResult> FrameReviewChanged;
    public event EventHandler<IReadOnlyList<FrameReclassification>> FramesReclassified;
    public event EventHandler CalibrationSuggestionChanged;
    public event EventHandler SessionReset;

    public QualitySettings Settings => settings;
    public SessionStore Store => sessionStore;
    public SessionStore ObservableStore {
        get {
            return sessionStore;
        }
    }
    public CalibrationSuggestion CurrentCalibrationSuggestion => currentCalibrationSuggestion;
    public string ActiveSessionFolder => sessionStore.SessionFolder;
    public bool IsSequencerControlArmed { get { lock (controlSync) return controlTokens.Count > 0; } }

    public QualitySessionRuntime(
        IProfileService profileService,
        IImageSaveMediator imageSaveMediator,
        IGuiderMediator guiderMediator,
        ISequenceMediator sequenceMediator,
        QualitySettings settings) {

        this.profileService = profileService;
        this.imageSaveMediator = imageSaveMediator;
        this.sequenceMediator = sequenceMediator;
        this.settings = settings;
        sessionStore = new SessionStore(directoryResolver: frame => SessionPathResolver.Resolve(
            settings.SessionStorageModeIndex, settings.SessionOutputDirectory, frame.OriginalPath));
        guideCollector = new GuideCollector(guiderMediator);
        referenceReview = new ReferenceReview(baseline, qualityEngine, stellarAnalysis);

        imageSaveMediator.BeforeFinalizeImageSaved += BeforeFinalizeImageSaved;
        imageSaveMediator.ImageSaved += ImageSaved;
    }

    public void AttachWeatherMediator(IWeatherDataMediator mediator) => weatherDataMediator = mediator;

    public string ArmSequencerControl() {
        if (!settings.Enabled) return "";
        var token = Guid.NewGuid().ToString("N");
        lock (controlSync) controlTokens[token] = DateTime.UtcNow;
        Logger.Info($"QualitySessionMeter: armed Valid Frame Target block {token[..8]}.");
        return token;
    }

    public void DisarmSequencerControl(string token) {
        if (string.IsNullOrWhiteSpace(token)) return;
        lock (controlSync) {
            controlTokens.Remove(token);
            reservedControlTokens.Remove(token);
        }
    }

    public GuideExposureMetrics GetRecentGuideMetrics(double lookbackSeconds = 10) =>
        guideCollector.GetRecentMetrics(lookbackSeconds, settings.ExcursionThreshold);

    public async Task<string> RestoreRejectedFileAsync(FrameQualityResult frame) {
        if (frame == null) throw new ArgumentNullException(nameof(frame));
        var restored = await rejectedFileService.RestoreAsync(frame);
        frame.FinalPath = restored;
        await sessionStore.RefreshArtifactsAsync();
        FrameReviewChanged?.Invoke(this, frame);
        return restored;
    }

    public void ApplyCurrentCalibrationSuggestion() {
        var suggestion = currentCalibrationSuggestion;
        if (suggestion?.Available != true) return;
        CalibrationSuggestionEngine.Apply(suggestion, settings);
        currentCalibrationSuggestion = suggestion.AsApplied();
        Logger.Info($"QualitySessionMeter calibration applied for {suggestion.Context}: RMS {settings.MaxGuideRms:0.00}, excursion {settings.ExcursionThreshold:0.00}, hard {settings.HardExcursionThreshold:0.00}, star loss {settings.MaxStarLossPercent:0.0}%, bg +{settings.MaxBackgroundIncreasePercent:0.0}/-{settings.MaxBackgroundDecreasePercent:0.0}%.");
        CalibrationSuggestionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void IgnoreCurrentCalibrationSuggestion() {
        if (!string.IsNullOrWhiteSpace(currentCalibrationSuggestion?.Context)) {
            ignoredCalibrationContexts.Add(currentCalibrationSuggestion.Context);
        }
        currentCalibrationSuggestion = new CalibrationSuggestion();
        CalibrationSuggestionChanged?.Invoke(this, EventArgs.Empty);
    }

    // A frame still being saved when a block starts was exposed before it and does not belong to it.
    private bool TryReserveControlToken(DateTime exposureStartUtc, out string token) {
        lock (controlSync) {
            token = controlTokens.Where(t => !reservedControlTokens.Contains(t.Key) && (exposureStartUtc == DateTime.MinValue || t.Value <= exposureStartUtc))
                .OrderBy(t => t.Value).Select(t => t.Key).FirstOrDefault() ?? "";
            if (string.IsNullOrWhiteSpace(token)) return false;
            reservedControlTokens.Add(token);
            return true;
        }
    }

    public bool IsSequenceRunning => HasAdvancedSequenceEvidence();

    private bool HasAdvancedSequenceEvidence() {
        try {
            return Compatibility.HostApi.IsSequenceRunning(sequenceMediator);
        } catch {
            return false;
        }
    }

    private FrameSourceInfo CaptureSource(string sequenceTitle, DateTime exposureStart) {
        bool controlled = TryReserveControlToken(NormalizeUtc(exposureStart), out var token);
        var resolved = FrameSourcePolicy.Resolve(
            settings.MonitoringScope,
            controlled,
            sequenceTitle,
            // Asking the sequencer can wait on a lock the running block holds, so it is asked only when nothing else tells.
            !controlled && string.IsNullOrWhiteSpace(sequenceTitle) && HasAdvancedSequenceEvidence());
        return new FrameSourceInfo {
            Kind = resolved.Kind,
            SequenceTitle = resolved.SequenceTitle,
            QsmControlled = resolved.QsmControlled,
            MonitoringEligible = resolved.MonitoringEligible,
            FileActionEligible = resolved.FileActionEligible,
            ControlToken = token,
            ProvenanceFrozen = true
        };
    }

    private void FreezeSource(int imageId, int exposureNumber, DateTime exposureStart, FrameSourceInfo source) {
        lock (sourceSync) {
            var cutoff = DateTime.UtcNow.AddMinutes(-10);
            pendingSources.RemoveAll(x => x.CapturedUtc < cutoff);
            // Keep provenance but release abandoned pixel copies (at most eight pending central fields).
            foreach (var pending in pendingSources.Take(Math.Max(0, pendingSources.Count - 7))) pending.Source.ImageSample = null;
            pendingSources.Add(new PendingFrameSource(
                imageId,
                exposureNumber,
                NormalizeUtc(exposureStart),
                source,
                DateTime.UtcNow));
        }
    }

    private bool TryTakeFrozenSource(int imageId, int exposureNumber, DateTime exposureStart, out FrameSourceInfo source) {
        source = null;
        var normalized = NormalizeUtc(exposureStart);
        lock (sourceSync) {
            var cutoff = DateTime.UtcNow.AddMinutes(-10);
            pendingSources.RemoveAll(x => x.CapturedUtc < cutoff);
            int index = pendingSources.FindIndex(x => x.Matches(imageId, exposureNumber, normalized));
            if (index < 0) return false;
            source = pendingSources[index].Source;
            pendingSources.RemoveAt(index);
            return true;
        }
    }

    private async Task BeforeFinalizeImageSaved(object sender, BeforeFinalizeImageSavedEventArgs e) {
        if (!settings.Enabled || e?.Image?.RawImageData?.MetaData?.Image == null) return;
        if (e.Image.RawImageData.MetaData.Image.ImageType != CaptureSequence.ImageTypes.LIGHT) return;

        var meta = e.Image.RawImageData.MetaData;
        var raw = e.Image.RawImageData;
        var source = CaptureSource(meta.Sequence?.Title ?? "", meta.Image.ExposureStart);
        // Geometry belongs to acquisition metadata and survives disabled or unavailable pixel analysis.
        source.ImageWidth = raw.Properties.Width;
        source.ImageHeight = raw.Properties.Height;
        source.SampleStep = raw.Properties.IsBayered ? 2 : 1;
        FreezeSource(meta.Image.Id, meta.Image.ExposureNumber, meta.Image.ExposureStart, source);
        if (!source.MonitoringEligible) return;
        if (settings.ImageEvidenceEnabled) {
            try {
                double pixelScale = meta.Telescope?.FocalLength > 0 && meta.Camera?.PixelSize > 0
                    ? 206.264806 * meta.Camera.PixelSize * Math.Max(1,meta.Camera.BinX) / meta.Telescope.FocalLength : double.NaN;
                source.ImageSample = ImageEvidenceAnalyzer.Capture(raw.Data?.FlatArray, raw.Properties.Width, raw.Properties.Height, raw.Properties.IsBayered,pixelScale,raw.Properties.BitDepth);
            } catch (Exception ex) {
                Logger.Warning($"QSM raw image evidence unavailable: {ex.Message}");
            }
        }

        try {
            var analysis = e.Image.RawImageData.StarDetectionAnalysis;
            if (analysis == null || analysis.DetectedStars <= 0) {
                var render = e.Image.RawImageData.RenderImage();
                render = await render.Stretch(
                    profileService.ActiveProfile.ImageSettings.AutoStretchFactor,
                    profileService.ActiveProfile.ImageSettings.BlackClipping,
                    profileService.ActiveProfile.ImageSettings.UnlinkedStretch);
                _ = await render.DetectStars(
                    false,
                    profileService.ActiveProfile.ImageSettings.StarSensitivity,
                    profileService.ActiveProfile.ImageSettings.NoiseReduction,
                    default,
                    default);
            }
        } catch (Exception ex) {
            Logger.Warning($"QualitySessionMeter star detection fallback failed: {ex.Message}");
        }
    }

    private void ImageSaved(object sender, ImageSavedEventArgs e) {
        if (!settings.Enabled || e?.MetaData?.Image == null) return;
        if (e.MetaData.Image.ImageType != CaptureSequence.ImageTypes.LIGHT) return;

        if (!TryTakeFrozenSource(
                e.MetaData.Image.Id,
                e.MetaData.Image.ExposureNumber,
                e.MetaData.Image.ExposureStart,
                out var source)) {
            Logger.Warning("QualitySessionMeter ignored a LIGHT because its acquisition provenance was not frozen before finalization.");
            return;
        }
        if (!source.MonitoringEligible) {
            Logger.Debug($"QualitySessionMeter ignored LIGHT from {source.SourceText}; scope={settings.MonitoringScope}.");
            return;
        }
        _ = ProcessImageAsync(e, source);
    }

    private async Task ProcessImageAsync(ImageSavedEventArgs e, FrameSourceInfo source) {
        Interlocked.Increment(ref waitingFrames);
        await processingLock.WaitAsync();
        Interlocked.Decrement(ref waitingFrames);

        if (!settings.Enabled) {
            source.ImageSample = null;
            processingLock.Release();
            return;
        }

        int assignedFrameIndex = Interlocked.Increment(ref frameIndex);
        DateTime frameTimestampUtc = DateTime.UtcNow;

        try {
            var meta = e.MetaData;
            var start = NormalizeUtc(meta.Image.ExposureStart);
            if (start != DateTime.MinValue) frameTimestampUtc = start;
            StartNewNightAfterPause(frameTimestampUtc);

            var guide = guideCollector.GetExposureMetrics(start, e.Duration, settings.ExcursionThreshold);
            var sample = source.ImageSample;
            string pierSide = meta.Telescope?.SideOfPier.ToString() ?? "Unknown";

            var key = new BaselineKey(
                fieldNames.Resolve(meta.Target?.Name, meta.Telescope?.Coordinates?.RADegrees ?? double.NaN, meta.Telescope?.Coordinates?.Dec ?? double.NaN),
                e.Filter ?? meta.FilterWheel?.Filter,
                e.Duration,
                meta.Camera?.Gain ?? -1,
                meta.Camera?.BinX ?? 1,
                meta.Camera?.BinY ?? 1,
                meta.Camera?.Name,
                meta.Camera?.Offset ?? -1,
                Compatibility.HostApi.ReadoutMode(meta.Camera),
                source.ImageWidth,
                source.ImageHeight,
                source.SampleStep,
                pierSide);

            var snapshot = baseline.GetSnapshot(key, settings.MinimumLearningFrames, frameTimestampUtc);
            var imageEvidence = new ImageEvidence();
            if (settings.ImageEvidenceEnabled) {
                var limits = settings.GetStarShapeLimits();
                try { imageEvidence = await Task.Run(() => stellarAnalysis.Analyze(key,sample,guide,snapshot,
                    e.StarDetectionAnalysis?.DetectedStars ?? -1,frameTimestampUtc,pierSide,settings)); }
                catch (Exception ex) {
                    imageEvidence = ImageEvidenceAnalyzer.Analyze(null, limits);
                    Logger.Warning($"QSM image evidence failed: {ex.Message}");
                }
            }
            source.ImageSample = null;
            var input = new FrameQualityInput {
                FrameIndex = assignedFrameIndex,
                TimestampUtc = frameTimestampUtc,
                OriginalPath = e.PathToImage?.IsFile == true ? e.PathToImage.LocalPath : e.PathToImage?.ToString(),
                Target = meta.Target?.Name ?? "",
                Filter = e.Filter ?? meta.FilterWheel?.Filter ?? "",
                ExposureSeconds = e.Duration,
                Gain = meta.Camera?.Gain ?? -1,
                BinX = meta.Camera?.BinX ?? 1,
                BinY = meta.Camera?.BinY ?? 1,
                Camera = meta.Camera?.Name ?? "",
                CameraOffset = key.CameraOffset,
                ReadoutModeIndex = key.ReadoutModeIndex,
                PierSide = pierSide,
                AltitudeDegrees = meta.Telescope?.Altitude ?? double.NaN,
                ImageWidth = key.ImageWidth,
                ImageHeight = key.ImageHeight,
                StarCount = e.StarDetectionAnalysis?.DetectedStars ?? -1,
                BackgroundMedian = e.Statistics?.Median ?? double.NaN,
                Baseline = snapshot,
                Guide = guide,
                GuideExpected = guideCollector.IsGuided,
                ImageEvidence = imageEvidence
            };

            var result = qualityEngine.Evaluate(input, settings);
            result.SourceKind = source.Kind;
            result.SequenceTitle = source.SequenceTitle;
            result.QsmControlled = source.QsmControlled;
            result.FileActionEligible = source.FileActionEligible;
            result.ProvenanceFrozen = source.ProvenanceFrozen;
            result.QsmControlToken = source.ControlToken;

            var prediction = predictiveEngine.Evaluate(sessionStore.Results, result, settings);
            result.PredictiveWarning = prediction.Warning;
            result.PredictiveConfidence = prediction.Confidence;
            result.PredictiveChannel = prediction.Channel;
            result.PredictiveMessage = prediction.Message;
            result.PredictiveFramesToThreshold = prediction.EstimatedFramesToThreshold;

            var environment = environmentalService.Capture(weatherDataMediator, result, settings);
            result.EnvironmentAvailable = environment.Available;
            result.CloudCover = environment.CloudCover;
            result.Humidity = environment.Humidity;
            result.WindSpeed = environment.WindSpeed;
            result.WindGust = environment.WindGust;
            result.SkyQuality = environment.SkyQuality;
            result.AmbientTemperature = environment.Temperature;
            result.DewPoint = environment.DewPoint;
            result.EnvironmentalHint = environment.CorrelationHint;

            bool couldTrain = ExposureAssessment.CanTrainBaseline(result);
            baseline.AddMeasurements(key, input.StarCount, input.BackgroundMedian, settings.BaselineWindow, frameTimestampUtc,
                ExposureAssessment.CanTrainStarCount(result), ExposureAssessment.CanTrainBackground(result));
            if (ExposureAssessment.CanTrainPhotometry(result)) {
                // Per-channel eligibility authorizes healthy warning frames as references too.
                stellarAnalysis.AddReference(key,sample,imageEvidence,result.Status==FrameStatus.Learning?FrameStatus.Learning:FrameStatus.Accepted,
                    frameTimestampUtc,pierSide,settings.BaselineWindow);
            }
            referenceReview.Record(key, input, result, couldTrain);

            if (result.Status == FrameStatus.Rejected && !settings.MonitorOnly && !result.FileActionEligible) {
                // Manual/external LIGHTs are assessed but never renamed or moved; this is policy, not a failure.
                Logger.Debug($"QualitySessionMeter kept rejected {source.SourceText} frame in place: file actions apply only to sequencer frames.");
            } else if (result.Status == FrameStatus.Rejected && !settings.MonitorOnly) {
                try {
                    result.FinalPath = await rejectedFileService.ApplyAsync(result.OriginalPath, settings, result.FileActionEligible);
                } catch (Exception ex) {
                    result.ErrorMessage = $"Rejected-file action failed: {ex.Message}";
                    Logger.Warning($"QualitySessionMeter rejected-file action failed: {ex.Message}");
                }
            }

            // The verdict goes out first. A sequence waiting for it must not depend on how fast the report disk is.
            sessionStore.Add(result);
            FrameProcessed?.Invoke(this, result);
            try {
                // With frames queued up, only the last one of the queue refreshes the report.
                await sessionStore.WriteAsync(result, summary: Volatile.Read(ref waitingFrames) == 0);
                SessionStorageError = sessionStore.StorageWarning;
            } catch (Exception ex) {
                SessionStorageError = "Session report could not be saved: " + ex.Message;
                Logger.Warning($"QualitySessionMeter {SessionStorageError}");
                // Report I/O must not replace a completed image assessment with an analysis error.
            }
            UpdateCalibrationSuggestion();

            try {
                await ReviewReferenceAsync(key, result);
            } catch (Exception ex) {
                Logger.Warning($"QualitySessionMeter reference review failed: {ex.Message}");
            }
        } catch (Exception ex) {
            Logger.Error(ex);
            var result = new FrameQualityResult {
                FrameIndex = assignedFrameIndex,
                TimestampUtc = frameTimestampUtc,
                OriginalPath = e.PathToImage?.IsFile == true ? e.PathToImage.LocalPath : e.PathToImage?.ToString(),
                FinalPath = e.PathToImage?.IsFile == true ? e.PathToImage.LocalPath : e.PathToImage?.ToString(),
                SourceKind = source.Kind,
                SequenceTitle = source.SequenceTitle,
                QsmControlled = source.QsmControlled,
                FileActionEligible = source.FileActionEligible,
                ProvenanceFrozen = source.ProvenanceFrozen,
                QsmControlToken = source.ControlToken,
                Status = FrameStatus.Error,
                OverallQuality = 0,
                ErrorMessage = ex.Message,
                ProbableCause = "Analysis failed",
                MonitorOnly = settings.MonitorOnly
            };
            sessionStore.Add(result);
            FrameProcessed?.Invoke(this, result);
            try { await sessionStore.WriteAsync(result, summary: true); } catch (Exception io) { Logger.Warning($"QualitySessionMeter report not written: {io.Message}"); }
        } finally {
            source.ImageSample = null;
            processingLock.Release();
        }
    }

    // N.I.N.A. often stays open for days. After six hours without a frame the references start again, and so does the report.
    private void StartNewNightAfterPause(DateTime frameTimeUtc) {
        var last = sessionStore.Results.LastOrDefault();
        if (last == null || frameTimeUtc - last.TimestampUtc <= TimeSpan.FromHours(6)) return;
        sessionStore.Reset();
        SessionStorageError = "";
        SessionReset?.Invoke(this, EventArgs.Empty);
    }

    private async Task ReviewReferenceAsync(BaselineKey key, FrameQualityResult latest) {
        var changes = referenceReview.Review(key, latest, sessionStore.Results, settings);
        if (changes.Count > 0) await ApplyReclassificationsAsync(changes);
    }

    private async Task ApplyReclassificationsAsync(List<FrameReclassification> changes) {
        foreach (var change in changes) {
            var previous = change.Previous;
            var next = change.Result;
            try {
                if (RejectedFileService.MayApplyAfterReferenceRevision(previous, next, settings)) {
                    next.FinalPath = await rejectedFileService.ApplyAsync(previous.FinalPath ?? previous.OriginalPath, settings, true);
                } else if (RejectedFileService.MayRestoreAfterReferenceRevision(previous, next, settings)) {
                    next.FinalPath = await rejectedFileService.RestoreAsync(previous);
                }
            } catch (Exception ex) {
                next.ErrorMessage = $"File action after reference revision failed: {ex.Message}";
                Logger.Warning($"QualitySessionMeter {next.ErrorMessage}");
            }
        }

        try {
            await sessionStore.ReplaceAsync(changes.Select(x => x.Result).ToArray());
        } catch (Exception ex) {
            SessionStorageError = "Session report could not be updated: " + ex.Message;
            Logger.Warning($"QualitySessionMeter {SessionStorageError}");
        }
        FramesReclassified?.Invoke(this, changes);
    }

    private void UpdateCalibrationSuggestion() {
        if (settings.AdaptiveThresholdMode == AdaptiveThresholdMode.Off) {
            if (currentCalibrationSuggestion.Available) {
                currentCalibrationSuggestion = new CalibrationSuggestion();
                CalibrationSuggestionChanged?.Invoke(this, EventArgs.Empty);
            }
            return;
        }

        var suggestion = calibrationEngine.Evaluate(sessionStore.Results, settings);
        if (suggestion.Available && ignoredCalibrationContexts.Contains(suggestion.Context)) suggestion = new CalibrationSuggestion();

        if (suggestion.Available && CalibrationSuggestionEngine.IsInEffect(suggestion, settings)) suggestion = suggestion.AsApplied();
        currentCalibrationSuggestion = suggestion;
        CalibrationSuggestionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ResetSession() {
        processingLock.Wait();
        try {
            baseline.Clear();
            stellarAnalysis.Clear();
            referenceReview.Clear();
            sessionStore.Reset();
            SessionStorageError = "";
            Interlocked.Exchange(ref frameIndex, 0);
            ignoredCalibrationContexts.Clear();
            currentCalibrationSuggestion = new CalibrationSuggestion();
            lock (sourceSync) pendingSources.Clear();
            fieldNames.Clear();
        } finally {
            processingLock.Release();
        }
        CalibrationSuggestionChanged?.Invoke(this, EventArgs.Empty);
        SessionReset?.Invoke(this, EventArgs.Empty);
    }

    private static DateTime NormalizeUtc(DateTime value) {
        if (value == DateTime.MinValue) return value;
        return value.Kind switch {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Local).ToUniversalTime()
        };
    }

    private static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);

    private sealed record PendingFrameSource(
        int ImageId,
        int ExposureNumber,
        DateTime ExposureStartUtc,
        FrameSourceInfo Source,
        DateTime CapturedUtc) {

        public bool Matches(int imageId, int exposureNumber, DateTime exposureStartUtc) {
            if (ImageId >= 0 && imageId >= 0) return ImageId == imageId;
            if (ExposureNumber >= 0 && exposureNumber >= 0 && ExposureNumber != exposureNumber) return false;
            if (ExposureStartUtc == DateTime.MinValue || exposureStartUtc == DateTime.MinValue) return ExposureNumber == exposureNumber;
            return Math.Abs((ExposureStartUtc - exposureStartUtc).TotalSeconds) <= 1.0;
        }
    }

    public void Dispose() {
        if (disposed) return;
        disposed = true;
        imageSaveMediator.BeforeFinalizeImageSaved -= BeforeFinalizeImageSaved;
        imageSaveMediator.ImageSaved -= ImageSaved;
        guideCollector.Dispose();
        lock (controlSync) {
            controlTokens.Clear();
            reservedControlTokens.Clear();
        }
        lock (sourceSync) pendingSources.Clear();
        processingLock.Dispose();
    }
}

public static class QualitySessionRuntimeRegistry {
    private static readonly object Sync = new();
    private static QualitySessionRuntime instance;

    public static QualitySessionRuntime GetOrCreate(
        IProfileService profileService,
        IImageSaveMediator imageSaveMediator,
        IGuiderMediator guiderMediator,
        ISequenceMediator sequenceMediator,
        QualitySettings settings) {
        lock (Sync) {
            instance ??= new QualitySessionRuntime(profileService, imageSaveMediator, guiderMediator, sequenceMediator, settings);
            return instance;
        }
    }

    public static QualitySessionRuntime Current { get { lock (Sync) return instance; } }

    public static void DisposeCurrent() {
        lock (Sync) {
            instance?.Dispose();
            instance = null;
        }
    }
}
