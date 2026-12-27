#if !NETFRAMEWORK
using NINA.Plugin.Interfaces;
#endif
using NINA.Plugin.QualitySessionMeter.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace NINA.Plugin.QualitySessionMeter.Core;

/// <summary>
/// Read-only, assembly-decoupled integration contract for companion plugins such as Touch 'n' Stars.
/// Communication stays inside N.I.N.A. through IMessageBroker; QSM does not open another network port.
/// A companion/server plugin may expose the returned plain Dictionary/List payload through its own API.
/// </summary>
// N.I.N.A. 2 has no message broker. The snapshot is then served only by the web pages.
public sealed class QualitySessionMobileBridge
#if !NETFRAMEWORK
    : ISubscriber, IDisposable
#endif
{
    public const int ContractVersion = 1;
    public const string RequestSnapshotTopic = "QualitySessionMeter.ApiV1.RequestSnapshot";
    public const string SnapshotTopic = "QualitySessionMeter.ApiV1.Snapshot";

    private const int DefaultRecentFrames = 160;
    private const double LiveGuideWindowSeconds = 20;
    private const int MaxLiveGuideSamples = 120;
#if !NETFRAMEWORK
    private readonly IMessageBroker broker;
    private bool disposed;

    public QualitySessionMobileBridge(IMessageBroker broker) {
        this.broker = broker ?? throw new ArgumentNullException(nameof(broker));
        broker.Subscribe(RequestSnapshotTopic, this);
    }

    public async Task OnMessageReceived(IMessage message) {
        if (disposed || message == null || !string.Equals(message.Topic, RequestSnapshotTopic, StringComparison.Ordinal)) return;

        // Keep V1 read-only and deterministic. A future write/control contract must be explicitly versioned
        // and safety-reviewed instead of piggy-backing commands onto this snapshot request.
        var snapshot = BuildSnapshot();
        var response = new QsmBrokerMessage(
            SnapshotTopic,
            snapshot,
            message.MessageId,
            new Dictionary<string, object> {
                ["contract"] = "quality-session-meter/v1",
                ["readOnly"] = true
            });

        await broker.Publish(response);
    }
#endif

    public static IDictionary<string, object> BuildSnapshot() {
        var runtime = QualitySessionRuntimeRegistry.Current;
        if (runtime == null) {
            return new Dictionary<string, object> {
                ["contractVersion"] = ContractVersion,
                ["available"] = false,
                ["readOnly"] = true,
                ["message"] = "QualitySessionMeter runtime is not initialized yet.",
                ["frames"] = new List<object>()
            };
        }

        var settings = runtime.Settings;
        // The remote monitor must follow the same active session the in-host UI is showing.
        var allFrames = runtime.ObservableStore?.Results?.ToArray() ?? Array.Empty<FrameQualityResult>();
        var recentFrames = allFrames.TakeLast(DefaultRecentFrames).ToArray();
        var current = allFrames.LastOrDefault();
        var liveGuide = runtime.GetRecentGuideMetrics(LiveGuideWindowSeconds);

        int accepted = allFrames.Count(x => x.Status == FrameStatus.Accepted);
        int warnings = allFrames.Count(x => x.Status == FrameStatus.Warning);
        int rejected = allFrames.Count(x => x.Status == FrameStatus.Rejected);
        int learning = allFrames.Count(x => x.Status == FrameStatus.Learning);
        int errors = allFrames.Count(x => x.Status == FrameStatus.Error);
        int usable = allFrames.Count(x => x.IsUsable);
        double acceptanceRate = usable + rejected == 0 ? 0 : usable * 100.0 / (usable + rejected);
        double sessionQuality = allFrames.Where(x => x.IsUsable).Select(x => x.OverallQuality).DefaultIfEmpty(0).Average();
        double sessionConfidence = allFrames.Where(x => x.IsUsable && Finite(x.ConfidenceScore))
            .Select(x => x.ConfidenceScore).DefaultIfEmpty(0).Average();

        var result = new Dictionary<string, object> {
            ["contractVersion"] = ContractVersion,
            ["assessmentVersion"] = ExposureAssessment.Version,
            ["available"] = true,
            ["readOnly"] = true,
            ["generatedUtc"] = DateTimeOffset.UtcNow.ToString("O"),
            ["mode"] = new Dictionary<string, object> {
                ["enabled"] = settings.Enabled,
                ["monitorOnly"] = settings.MonitorOnly,
                ["monitoringScope"] = settings.MonitoringScope.ToString(),
                // Contract version 1 promises these four fields.
                ["syntheticMode"] = false,
                ["syntheticRunning"] = false,
                ["syntheticStatus"] = "OFF",
                ["syntheticSessionName"] = ""
            },
            ["summary"] = new Dictionary<string, object> {
                ["captured"] = allFrames.Length,
                ["accepted"] = accepted,
                ["usable"] = usable,
                ["warning"] = warnings,
                ["rejected"] = rejected,
                ["learning"] = learning,
                ["errors"] = errors,
                ["acceptanceRate"] = acceptanceRate,
                ["sessionQuality"] = sessionQuality,
                ["sessionConfidence"] = sessionConfidence
            },
            ["settings"] = new Dictionary<string, object> {
                ["minimumLearningFrames"] = settings.MinimumLearningFrames,
                ["baselineWindow"] = settings.BaselineWindow,
                ["enableGuideRms"] = settings.EnableGuideRms,
                ["maxGuideRms"] = settings.MaxGuideRms,
                ["enableSustainedExcursion"] = settings.EnableSustainedExcursion,
                ["excursionThreshold"] = settings.ExcursionThreshold,
                ["excursionMinimumDuration"] = settings.ExcursionMinimumDuration,
                ["enableHardExcursion"] = settings.EnableHardExcursion,
                ["hardExcursionThreshold"] = settings.HardExcursionThreshold,
                ["enableStarCount"] = settings.EnableStarCount,
                ["maxStarLossPercent"] = settings.MaxStarLossPercent,
                ["enableBackground"] = settings.EnableBackground,
                ["maxBackgroundIncreasePercent"] = settings.MaxBackgroundIncreasePercent,
                ["maxBackgroundDecreasePercent"] = settings.MaxBackgroundDecreasePercent,
                ["predictiveWarningsEnabled"] = settings.PredictiveWarningsEnabled,
                ["environmentalCorrelationEnabled"] = settings.EnvironmentalCorrelationEnabled,
                ["imageEvidenceEnabled"] = settings.ImageEvidenceEnabled,
                ["verifyStarCountWithFlux"] = settings.VerifyStarCountWithFlux,
                ["rejectSignalDegradation"] = settings.RejectSignalDegradation,
                ["maxCloudSignalLossPercent"] = settings.MaxCloudSignalLossPercent,
                ["minimumSessionSignalPercent"] = settings.MinimumSessionSignalPercent,
                ["maxMeasuredFluxLossPercent"] = settings.MaxMeasuredFluxLossPercent,
                ["rejectStellarHalo"] = settings.RejectStellarHalo,
                ["maxHaloRatio"] = settings.MaxHaloRatio,
                ["haloReviewRatio"] = settings.HaloReviewRatio,
                ["rejectWideStars"] = settings.RejectWideStars,
                ["maxStarSizeRatio"] = settings.MaxStarSizeRatio,
                ["starSizeReviewRatio"] = settings.StarSizeReviewRatio,
                ["rejectLowSignalWeight"] = settings.RejectLowSignalWeight,
                ["minSignalWeightPercent"] = settings.MinSignalWeightPercent,
                ["signalWeightReviewPercent"] = settings.SignalWeightReviewPercent
            },
            ["series"] = new Dictionary<string, object> {
                ["quality"] = Series("Quality", "#8AB4F8", "score", "0–100; higher is better"),
                ["confidence"] = Series("Evidence strength", "#C58AF9", "score", "0–100 diagnostic index; not a calibrated probability"),
                ["guideRms"] = Series("Guide RMS", "#81C995", "arcsec", "absolute RMS; lower is better"),
                ["starDelta"] = Series("Stars Δ", "#FDD663", "% vs rolling baseline", "negative means fewer stars than the rolling clean-frame reference"),
                ["backgroundDelta"] = Series("Background Δ", "#F28B82", "% vs rolling baseline", "positive = brighter than baseline; negative = darker")
            },
            ["guidingLive"] = MobileLiveGuide(liveGuide),
            ["currentFrame"] = current == null ? null : MobileFrame(current),
            ["frames"] = recentFrames.Select(x => (object)MobileFrame(x)).ToList()
        };

        return result;
    }

    private static IDictionary<string, object> MobileLiveGuide(GuideExposureMetrics metrics) {
        var source = metrics?.Series?.TakeLast(MaxLiveGuideSamples).ToArray() ?? Array.Empty<GuideSample>();
        var ra = source.Where(x => Finite(x.RaArcsec)).Select(x => x.RaArcsec).ToArray();
        var dec = source.Where(x => Finite(x.DecArcsec)).Select(x => x.DecArcsec).ToArray();
        var latest = source.LastOrDefault();
        return new Dictionary<string, object> {
            ["hasData"] = metrics?.HasData == true && source.Length > 0,
            ["windowSeconds"] = LiveGuideWindowSeconds,
            ["samples"] = source.Length,
            ["rmsTotalArcsec"] = JsonNumber(metrics?.RmsArcsec ?? double.NaN),
            ["rmsRaArcsec"] = JsonNumber(AxisRms(ra)),
            ["rmsDecArcsec"] = JsonNumber(AxisRms(dec)),
            ["maxExcursionArcsec"] = JsonNumber(metrics?.MaxExcursionArcsec ?? double.NaN),
            ["latestUtc"] = latest == null ? null : latest.TimestampUtc.ToUniversalTime().ToString("O"),
            ["latestRaArcsec"] = latest == null ? null : JsonNumber(latest.RaArcsec),
            ["latestDecArcsec"] = latest == null ? null : JsonNumber(latest.DecArcsec),
            ["latestTotalArcsec"] = latest == null ? null : JsonNumber(latest.TotalArcsec),
            ["series"] = source.Select(x => (object)new Dictionary<string, object> {
                ["timestampUtc"] = x.TimestampUtc.ToUniversalTime().ToString("O"),
                ["raArcsec"] = JsonNumber(x.RaArcsec),
                ["decArcsec"] = JsonNumber(x.DecArcsec),
                ["totalArcsec"] = JsonNumber(x.TotalArcsec)
            }).ToList()
        };
    }

    private static double AxisRms(double[] values) => values == null || values.Length == 0
        ? double.NaN
        : Math.Sqrt(values.Select(x => x * x).Average());

    private static IDictionary<string, object> MobileFrame(FrameQualityResult frame) => new Dictionary<string, object> {
        ["assessmentVersion"] = frame.AssessmentVersion,
        ["decisionSummary"] = frame.DecisionSummary,
        ["why"] = frame.WhyText,
        ["checks"] = frame.Checks.Select(c => new Dictionary<string, object> {
            ["name"] = c.Name, ["state"] = c.State.ToString(), ["stateText"] = c.StateText, ["value"] = c.Value, ["note"] = c.Note
        }).ToArray(),
        ["reviewReasons"] = frame.ReviewReasons,
        ["guideFalsePositive"] = frame.GuideFalsePositive,
        ["starCountFalsePositive"] = frame.StarCountFalsePositive,
        ["extendedStarProofPng"] = frame.ImageEvidence.ExtendedPreviewPngBase64,
        ["extendedStarCheckAvailable"] = frame.ImageEvidence.ExtendedAvailable,
        ["verifiedStarRegions"] = frame.ImageEvidence.VerifiedRegions,
        ["starRemotePeak"] = JsonNumber(frame.ImageEvidence.RemotePeakStrength),
        ["starRemotePeakLimitPercent"] = frame.ImageEvidence.Limits.MaxRemotePeakPercent,
        ["starRemotePeakSupport"] = JsonNumber(frame.ImageEvidence.RemotePeakSupport),
        ["stableOpticalRegions"] = frame.ImageEvidence.StableOpticalRegions,
        ["shapeReferenceVerified"] = frame.ImageEvidence.ShapeReferenceVerified,
        ["rawCompromisedRegions"] = frame.ImageEvidence.RawCompromisedRegions,
        ["starSearchRadiusArcsec"] = JsonNumber(frame.ImageEvidence.SearchRadiusArcsec),
        ["relativeStellarFlux"] = JsonNumber(frame.ImageEvidence.RelativeFlux),
        ["relativeStellarFluxUpperBound"] = JsonNumber(frame.ImageEvidence.RelativeFluxUpperBound),
        ["stellarPhotometryState"] = frame.ImageEvidence.PhotometryState.ToString(),
        ["expectedReferenceStars"] = frame.ImageEvidence.ExpectedReferenceStars,
        ["missingReferenceStars"] = frame.ImageEvidence.MissingReferenceStars,
        ["affectedStarFraction"] = JsonNumber(frame.ImageEvidence.AffectedStarFraction),
        ["lowerQuartileRelativeStellarFlux"] = JsonNumber(frame.ImageEvidence.LowerQuartileRelativeFlux),
        ["photometryRegionsMeasured"] = frame.ImageEvidence.PhotometryRegionsMeasured,
        ["photometryRegionsExpected"] = frame.ImageEvidence.PhotometryRegionsExpected,
        ["photometryCoverageReliable"] = frame.ImageEvidence.PhotometryCoverageReliable,
        ["spatialSignalInconsistent"] = frame.ImageEvidence.SpatialSignalInconsistent,
        ["regionalSignalMinimum"] = JsonNumber(frame.ImageEvidence.RegionalSignalMinimum),
        ["regionalSignalUpperMinimum"] = JsonNumber(frame.ImageEvidence.RegionalSignalUpperMinimum),
        ["haloMeasured"] = frame.ImageEvidence.HaloMeasured,
        ["haloRatio"] = JsonNumber(frame.ImageEvidence.HaloRatio),
        ["haloIndex"] = JsonNumber(frame.ImageEvidence.HaloIndex),
        ["haloReferenceFrames"] = frame.ImageEvidence.HaloReferenceFrames,
        ["starSizeRatio"] = JsonNumber(frame.ImageEvidence.StarSizeRatio),
        ["signalWeightRatio"] = JsonNumber(frame.ImageEvidence.SignalWeightRatio),
        ["starSizeReference"] = JsonNumber(frame.ImageEvidence.StarSizeReference),
        ["altitudeDegrees"] = JsonNumber(frame.AltitudeDegrees),
        ["stellarRegions"] = frame.ImageEvidence.Regions.Select(r => new Dictionary<string, object> {
            ["regionId"] = r.RegionId, ["background"] = JsonNumber(r.Background), ["noise"] = JsonNumber(r.Noise),
            ["photometryState"] = r.PhotometryState.ToString(), ["relativeFlux"] = JsonNumber(r.RelativeFlux),
            ["relativeFluxUpperBound"] = JsonNumber(r.RelativeFluxUpperBound), ["matchedStars"] = r.MatchedStars,
            ["expectedReferenceStars"] = r.ExpectedReferenceStars, ["missingReferenceStars"] = r.MissingReferenceStars,
            ["eccentricity"] = JsonNumber(r.Eccentricity), ["shapeReferenceFrames"] = r.ShapeReferenceFrames,
            ["shapeReferenceEccentricity"] = JsonNumber(r.ShapeReferenceEccentricity), ["shapeReferenceScatter"] = JsonNumber(r.ShapeReferenceScatter),
            ["stableOpticalElongation"] = r.StableOpticalElongation
        }).ToArray(),
        ["backgroundGrid"] = frame.ImageEvidence.BackgroundGrid.Select(r => new Dictionary<string, object> {
            ["tileId"] = r.TileId, ["x"] = JsonNumber(r.X), ["y"] = JsonNumber(r.Y), ["median"] = JsonNumber(r.Median),
            ["noise"] = JsonNumber(r.Noise), ["samples"] = r.Samples
        }).ToArray(),
        ["minimumSessionSignalPercent"] = JsonNumber(frame.ImageEvidence.MinimumSessionSignalPercent),
        ["sessionRelativeStellarFlux"] = JsonNumber(frame.ImageEvidence.SessionRelativeFlux),
        ["stellarSignalTrendUsed"] = frame.ImageEvidence.SignalTrendUsed,
        ["stellarSignalTrendPercentPerHour"] = JsonNumber(frame.ImageEvidence.SignalTrendPercentPerHour),
        ["matchedStars"] = frame.ImageEvidence.MatchedStars,
        ["stellarReferenceFrames"] = frame.ImageEvidence.ReferenceFrames,
        ["stellarPhotometryAvailable"] = frame.ImageEvidence.PhotometryAvailable,
        ["stellarReferenceAgeMinutes"] = JsonNumber(frame.ImageEvidence.ReferenceAgeMinutes),
        ["starFwhmPixels"] = JsonNumber(frame.ImageEvidence.FwhmPixels),
        ["starFwhmRatio"] = JsonNumber(frame.ImageEvidence.FwhmRatio),
        ["secondPassText"] = frame.SecondPassText,
        ["starProofPng"] = frame.ImageEvidence.PreviewPngBase64,
        ["starProofCaption"] = frame.ImageEvidence.PreviewCaption,
        ["starEccentricity"] = JsonNumber(frame.ImageEvidence.Eccentricity),
        ["starMedianFlux"] = JsonNumber(frame.ImageEvidence.MedianFlux),
        ["starDoublePeak"] = JsonNumber(frame.ImageEvidence.DoublePeakStrength),
        ["imageEvidenceAvailable"] = frame.ImageEvidence.Available,
        ["imageEvidenceAttempted"] = frame.ImageEvidence.Attempted,
        ["imageEvidenceCompromised"] = frame.ImageEvidence.Compromised,
        ["imageEvidenceHasRescueMargin"] = frame.ImageEvidence.HasRescueMargin,
        ["starEccentricityLimit"] = frame.ImageEvidence.Limits.MaxEccentricity,
        ["starRescueEccentricityLimit"] = frame.ImageEvidence.Limits.RescueMaxEccentricity,
        ["starTailLimitPercent"] = frame.ImageEvidence.Limits.MaxTailPercent,
        ["starDoublePeakLimitPercent"] = frame.ImageEvidence.Limits.MaxDoublePeakPercent,
        ["imageAnalysisMilliseconds"] = frame.ImageEvidence.ElapsedMilliseconds,
        ["imageEvidenceDetail"] = frame.ImageEvidence.Detail,
        ["imageStarsMeasured"] = frame.ImageEvidence.Stars,
        ["starAxisRatio"] = JsonNumber(frame.ImageEvidence.AxisRatio),
        ["starTailStrength"] = JsonNumber(frame.ImageEvidence.TailStrength),
        ["frameIndex"] = frame.FrameIndex,
        ["timestampUtc"] = frame.TimestampUtc == default ? null : frame.TimestampUtc.ToUniversalTime().ToString("O"),
        ["status"] = frame.StatusText,
        ["quality"] = JsonNumber(frame.Status is FrameStatus.Learning or FrameStatus.Error ? double.NaN : frame.OverallQuality),
        ["confidence"] = JsonNumber(frame.ConfidenceScore),
        ["guideRmsArcsec"] = JsonNumber(frame.GuideRmsArcsec),
        ["stars"] = frame.StarCount >= 0 ? (object)frame.StarCount : null,
        ["starBaseline"] = JsonNumber(frame.StarBaseline),
        ["starDeltaPercent"] = JsonNumber(frame.StarDeviationPercent),
        ["background"] = JsonNumber(frame.BackgroundMedian),
        ["backgroundBaseline"] = JsonNumber(frame.BackgroundBaseline),
        ["backgroundDeltaPercent"] = JsonNumber(frame.BackgroundDeviationPercent),
        ["target"] = frame.Target ?? "",
        ["filter"] = frame.Filter ?? "",
        ["exposureSeconds"] = frame.ExposureSeconds,
        ["gain"] = frame.Gain,
        ["binX"] = frame.BinX,
        ["binY"] = frame.BinY,
        ["camera"] = frame.Camera ?? "",
        ["cameraOffset"] = frame.CameraOffset,
        ["readoutModeIndex"] = frame.ReadoutModeIndex,
        ["pierSide"] = frame.PierSide ?? "",
        ["imageWidth"] = frame.ImageWidth,
        ["imageHeight"] = frame.ImageHeight,
        ["fileName"] = frame.FileName,
        ["originalFileName"] = frame.OriginalFileName,
        ["finalFileName"] = frame.FinalFileName,
        ["fileDisposition"] = frame.FileDispositionText,
        ["badFileApplied"] = frame.IsBadFileApplied,
        ["syntheticFile"] = false,
        ["sequenceTitle"] = frame.SequenceTitle ?? "",
        ["maxGuideExcursionArcsec"] = JsonNumber(frame.MaxGuideExcursionArcsec),
        ["guidePattern"] = frame.GuidePatternText,
        ["guidePatternConfidence"] = JsonNumber(frame.GuidePatternConfidence),
        ["starTrend"] = frame.StarTrendKind.ToString(),
        ["backgroundTrend"] = frame.BackgroundTrendKind.ToString(),
        ["probableCause"] = frame.ProbableCause ?? "",
        // "reason" keeps the machine rule codes for API consumers; people read reasonText and statusLabel.
        ["reason"] = string.Join(" · ", new[] { string.Join(", ", frame.RejectReasons), frame.ErrorMessage ?? "" }.Where(x => !string.IsNullOrWhiteSpace(x))),
        ["reasonText"] = frame.ReasonText,
        ["statusLabel"] = frame.StatusLabel,
        ["markerCodes"] = RejectionVisual.GetIcons(frame),
        ["referenceRevised"] = frame.ReferenceRevised,
        ["qsmControlled"] = frame.QsmControlled,
        ["source"] = frame.SourceText,
        ["predictiveWarning"] = frame.PredictiveWarning,
        ["prediction"] = frame.PredictionText ?? "",
        ["environmentAvailable"] = frame.EnvironmentAvailable,
        ["environmentHint"] = frame.EnvironmentalHint ?? ""
    };

    private static IDictionary<string, object> Series(string label, string color, string unit, string meaning) =>
        new Dictionary<string, object> {
            ["label"] = label,
            ["color"] = color,
            ["unit"] = unit,
            ["meaning"] = meaning
        };

    private static object JsonNumber(double value) => Finite(value) ? (object)value : null;
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

#if !NETFRAMEWORK
    public void Dispose() {
        if (disposed) return;
        disposed = true;
        broker.Unsubscribe(RequestSnapshotTopic, this);
    }

    private sealed class QsmBrokerMessage : IMessage {
        public QsmBrokerMessage(string topic, object content, Guid? correlationId, IDictionary<string, object> customHeaders) {
            Topic = topic;
            Content = content;
            CorrelationId = correlationId;
            CustomHeaders = customHeaders ?? new Dictionary<string, object>();
            SentAt = DateTimeOffset.UtcNow;
            MessageId = Guid.NewGuid();
        }

        public Guid SenderId => PluginConstants.Identifier;
        public string Sender => PluginConstants.Name;
        public DateTimeOffset SentAt { get; }
        public Guid MessageId { get; }
        public DateTimeOffset? Expiration => SentAt.AddSeconds(10);
        public Guid? CorrelationId { get; }
        public int Version => ContractVersion;
        public IDictionary<string, object> CustomHeaders { get; }
        public string Topic { get; }
        public object Content { get; }
    }
#endif
}
