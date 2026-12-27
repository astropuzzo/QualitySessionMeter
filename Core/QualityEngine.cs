using NINA.Plugin.QualitySessionMeter.Models;
using NINA.Plugin.QualitySessionMeter.Settings;
using System;
using System.Collections.Generic;
using System.Linq;

namespace NINA.Plugin.QualitySessionMeter.Core;

public sealed class QualityEngine {
    private readonly ConfidenceEngine confidenceEngine = new();
    private readonly GuidePatternAnalyzer guidePatternAnalyzer = new();

    public FrameQualityResult Evaluate(FrameQualityInput input, QualitySettings settings) {
        var result = new FrameQualityResult {
            AssessmentVersion = settings.UseExposureAssessment ? ExposureAssessment.Version : "1.3",
            ImageEvidence = input.ImageEvidence ?? new ImageEvidence(),
            FrameIndex = input.FrameIndex,
            TimestampUtc = input.TimestampUtc,
            OriginalPath = input.OriginalPath,
            FinalPath = input.OriginalPath,
            Target = input.Target,
            Filter = input.Filter,
            ExposureSeconds = input.ExposureSeconds,
            Gain = input.Gain,
            BinX = input.BinX,
            BinY = input.BinY,
            Camera = input.Camera,
            CameraOffset = input.CameraOffset,
            ReadoutModeIndex = input.ReadoutModeIndex,
            PierSide = input.PierSide,
            AltitudeDegrees = input.AltitudeDegrees,
            ImageWidth = input.ImageWidth,
            ImageHeight = input.ImageHeight,
            StarCount = input.StarCount,
            BackgroundMedian = input.BackgroundMedian,
            GuideSamples = input.Guide?.Samples ?? 0,
            GuideRmsArcsec = input.Guide?.RmsArcsec ?? double.NaN,
            MaxGuideExcursionArcsec = input.Guide?.MaxExcursionArcsec ?? double.NaN,
            SustainedGuideExcursionSeconds = input.Guide?.MaxSustainedExcursionSeconds ?? double.NaN,
            StarBaseline = input.Baseline?.StarMedian ?? double.NaN,
            BackgroundBaseline = input.Baseline?.BackgroundMedian ?? double.NaN,
            StarTrendUsable = input.Baseline?.StarTrendUsable == true,
            StarTrendExpected = input.Baseline?.StarTrendExpectedNext ?? double.NaN,
            StarTrendPercentPerFrame = input.Baseline?.StarTrendPercentPerFrame ?? double.NaN,
            StarTrendR2 = input.Baseline?.StarTrendR2 ?? double.NaN,
            BackgroundTrendUsable = input.Baseline?.BackgroundTrendUsable == true,
            BackgroundTrendExpected = input.Baseline?.BackgroundTrendExpectedNext ?? double.NaN,
            BackgroundTrendPercentPerFrame = input.Baseline?.BackgroundTrendPercentPerFrame ?? double.NaN,
            BackgroundTrendR2 = input.Baseline?.BackgroundTrendR2 ?? double.NaN,
            MonitorOnly = settings.MonitorOnly
        };

        var reasons = new List<string>();
        if(settings.UseExposureAssessment) {
            if(result.StarTrendUsable && result.StarTrendExpected>0) result.StarBaseline=result.StarTrendExpected;
            if(result.BackgroundTrendUsable && result.BackgroundTrendExpected>0) result.BackgroundBaseline=result.BackgroundTrendExpected;
        }
        var dataErrors = new List<string>();

        bool guideRequired = settings.EnableGuideRms || settings.EnableSustainedExcursion || settings.EnableHardExcursion;
        bool guideHasData = input.Guide?.HasData == true;
        bool rmsAvailable = guideHasData && double.IsFinite(input.Guide.RmsArcsec) && input.Guide.RmsArcsec >= 0;
        bool peakAvailable = guideHasData && double.IsFinite(input.Guide.MaxExcursionArcsec) && input.Guide.MaxExcursionArcsec >= 0;
        bool durationAvailable = guideHasData && double.IsFinite(input.Guide.MaxSustainedExcursionSeconds) && input.Guide.MaxSustainedExcursionSeconds >= 0;
        bool guideAvailable = (!settings.EnableGuideRms || rmsAvailable)
            && (!settings.EnableHardExcursion || peakAvailable)
            && (!settings.EnableSustainedExcursion || (peakAvailable && durationAvailable));
        bool starDataAvailable = input.StarCount >= 0;
        bool backgroundDataAvailable = double.IsFinite(input.BackgroundMedian) && input.BackgroundMedian > 0;

        // A mount that is not guided has nothing to report; asking for guide data would put every frame up for review.
        if (guideRequired && !guideAvailable && (guideHasData || input.GuideExpected)) dataErrors.Add("GUIDE_DATA_UNAVAILABLE");
        if (settings.EnableStarCount && !starDataAvailable) dataErrors.Add("STAR_COUNT_UNAVAILABLE");
        if (settings.EnableBackground && !backgroundDataAvailable) dataErrors.Add("BACKGROUND_UNAVAILABLE");

        if (settings.EnableGuideRms && rmsAvailable) {
            result.GuidingQuality = ScoreUpper(input.Guide.RmsArcsec, settings.MaxGuideRms);
            if (input.Guide.RmsArcsec > settings.MaxGuideRms) reasons.Add("GUIDE_RMS");
        }

        if (peakAvailable && (settings.EnableSustainedExcursion || settings.EnableHardExcursion)) {
            var peakScore = ScoreBetween(input.Guide.MaxExcursionArcsec, settings.ExcursionThreshold, settings.HardExcursionThreshold);
            var durationScore = settings.EnableSustainedExcursion && durationAvailable
                ? ScoreUpper(input.Guide.MaxSustainedExcursionSeconds, settings.ExcursionMinimumDuration)
                : 100.0;
            result.StabilityQuality = Math.Min(peakScore, durationScore);

            if (settings.EnableSustainedExcursion && durationAvailable &&
                input.Guide.MaxSustainedExcursionSeconds >= settings.ExcursionMinimumDuration &&
                input.Guide.MaxExcursionArcsec > settings.ExcursionThreshold) {
                reasons.Add("SUSTAINED_GUIDE_EXCURSION");
            }

            if (settings.EnableHardExcursion &&
                input.Guide.MaxExcursionArcsec >= settings.HardExcursionThreshold) {
                reasons.Add("HARD_GUIDE_EXCURSION");
            }
        }

        bool starsReady = !settings.EnableStarCount || input.Baseline?.StarsReady == true;
        bool measureStars = settings.EnableStarCount || (settings.ImageEvidenceEnabled && settings.RejectSignalDegradation);
        if (measureStars && input.Baseline?.StarsReady == true && starDataAvailable && input.Baseline.StarMedian > 0) {
            result.StarDeviationPercent = ((input.StarCount - result.StarBaseline) / result.StarBaseline) * 100.0;
            var loss = Math.Max(0, -result.StarDeviationPercent);
            if (settings.EnableStarCount) result.TransparencyQuality = ScoreUpper(loss, settings.MaxStarLossPercent);
            if (settings.EnableStarCount && loss > settings.MaxStarLossPercent) reasons.Add("STAR_COUNT_DROP");

            if (result.StarTrendUsable && result.StarTrendExpected > 0) {
                result.StarTrendResidualPercent = ((input.StarCount - result.StarTrendExpected) / result.StarTrendExpected) * 100.0;
            }
        }

        bool backgroundReady = !settings.EnableBackground || input.Baseline?.BackgroundReady == true;
        // The sky level corroborates signal loss even when its own rule is off, as the star count does.
        bool measureBackground = settings.EnableBackground || (settings.ImageEvidenceEnabled && settings.RejectSignalDegradation);
        if (measureBackground && input.Baseline?.BackgroundReady == true && backgroundDataAvailable && input.Baseline.BackgroundMedian > 0) {
            result.BackgroundDeviationPercent =
                ((input.BackgroundMedian - result.BackgroundBaseline) / result.BackgroundBaseline) * 100.0;

            if (settings.EnableBackground) {
                double threshold = result.BackgroundDeviationPercent >= 0
                    ? settings.MaxBackgroundIncreasePercent
                    : settings.MaxBackgroundDecreasePercent;

                result.BackgroundQuality = ScoreUpper(Math.Abs(result.BackgroundDeviationPercent), threshold);

                if (result.BackgroundDeviationPercent > settings.MaxBackgroundIncreasePercent) reasons.Add("BACKGROUND_HIGH");
                if (result.BackgroundDeviationPercent < -settings.MaxBackgroundDecreasePercent) reasons.Add("BACKGROUND_LOW");
            }

            if (result.BackgroundTrendUsable && result.BackgroundTrendExpected > 0) {
                result.BackgroundTrendResidualPercent =
                    ((input.BackgroundMedian - result.BackgroundTrendExpected) / result.BackgroundTrendExpected) * 100.0;
            }
        }

        var pattern = guidePatternAnalyzer.Analyze(input.Guide, settings);
        result.GuidePattern = pattern.Pattern;
        result.GuidePatternConfidence = pattern.Confidence;
        result.GuideDriftArcsecPerMinute = pattern.DriftArcsecPerMinute;
        result.GuideOscillationRangeArcsec = pattern.OscillationRangeArcsec;
        result.GuidePatternSignChanges = pattern.SignChanges;
        result.GuidePatternBurstiness = pattern.Burstiness;
        result.GuidePatternDetail = pattern.Detail;

        var scores = new[] {
            result.GuidingQuality,
            result.StabilityQuality,
            result.TransparencyQuality,
            result.BackgroundQuality
        }.Where(x => x.HasValue).Select(x => x.Value).ToArray();

        result.OverallQuality = scores.Length == 0
            ? (dataErrors.Count > 0 ? 0.0 : 100.0)
            : Combine(scores, settings.WorstMetricWeight);

        result.RejectReasons = reasons.Distinct().ToList();
        result.StarTrendKind = ClassifyStarTrend(input, result, settings, starsReady, starDataAvailable);
        result.BackgroundTrendKind = ClassifyBackgroundTrend(input, result, settings, backgroundReady, backgroundDataAvailable);

        if (!settings.UseExposureAssessment && dataErrors.Count > 0) {
            result.Status = FrameStatus.Error;
            result.ErrorMessage = string.Join(", ", dataErrors);
            result.ProbableCause = QualityVocabulary.Diagnosis(result);
            confidenceEngine.Apply(input, result, settings);
            result.DecisionSummary = "Not assessed: " + QualityVocabulary.LabelsInSentence(dataErrors) + ". The file is kept.";
            return result;
        }

        result.ReviewReasons.AddRange(dataErrors);
        if (dataErrors.Count > 0) result.ErrorMessage = QualityVocabulary.Labels(dataErrors);

        // A channel without a measurement cannot learn, so it must not keep the frame provisional.
        bool learning = (!starsReady && starDataAvailable) || (!backgroundReady && backgroundDataAvailable);
        if (reasons.Count > 0) {
            result.Status = FrameStatus.Rejected;
        } else if (learning) {
            result.Status = FrameStatus.Learning;
        } else if (result.OverallQuality < 65) {
            result.Status = FrameStatus.Warning;
        } else {
            result.Status = FrameStatus.Accepted;
        }

        if (settings.UseExposureAssessment) ExposureAssessment.Apply(input, result, settings);
        if (dataErrors.Count > 0 && result.Status != FrameStatus.Rejected) {
            bool measured = scores.Length > 0 || result.ImageEvidence.Available || result.ImageEvidence.PhotometryAvailable
                || (measureStars && starDataAvailable) || (settings.EnableBackground && backgroundDataAvailable);
            result.Status = !measured ? FrameStatus.Error : learning ? FrameStatus.Learning : FrameStatus.Warning;
            // Nothing was measured, so there is no quality to report; 100 would read as a perfect frame.
            if (!measured) result.OverallQuality = 0;
            string unavailable = QualityVocabulary.LabelsInSentence(dataErrors);
            result.DecisionSummary = result.Status switch {
                FrameStatus.Learning => "Provisional: " + unavailable + ". References are still being established.",
                FrameStatus.Warning => "Accepted for review: " + unavailable + ".",
                _ => "Not assessed: " + unavailable + "."
            };
        }
        confidenceEngine.Apply(input, result, settings);
        if (settings.UseExposureAssessment) {
            result.ConfidenceScore = Math.Min(result.ConfidenceScore, result.ImageEvidence.Available ? 85 : 65);
            result.ConfidenceReason = "Evidence strength, not a probability that the photograph is good or bad. " + result.DecisionSummary;
        }
        result.ProbableCause = QualityVocabulary.Diagnosis(result);
        return result;
    }

    private static TrendInterpretationKind ClassifyStarTrend(
        FrameQualityInput input,
        FrameQualityResult result,
        QualitySettings settings,
        bool ready,
        bool dataAvailable) {

        if (!settings.EnableStarCount || !ready || !dataAvailable) return TrendInterpretationKind.Unavailable;
        if (!result.StarTrendUsable || double.IsNaN(result.StarTrendResidualPercent)) return TrendInterpretationKind.Stable;
        if (result.RejectReasons.Contains("STAR_COUNT_DROP", StringComparer.Ordinal) ||
            result.StarTrendResidualPercent < -settings.MaxStarLossPercent) return TrendInterpretationKind.AbruptAnomaly;
        return TrendInterpretationKind.GradualChange;
    }

    private static TrendInterpretationKind ClassifyBackgroundTrend(
        FrameQualityInput input,
        FrameQualityResult result,
        QualitySettings settings,
        bool ready,
        bool dataAvailable) {

        if (!settings.EnableBackground || !ready || !dataAvailable) return TrendInterpretationKind.Unavailable;
        if (!result.BackgroundTrendUsable || double.IsNaN(result.BackgroundTrendResidualPercent)) return TrendInterpretationKind.Stable;
        if (result.RejectReasons.Contains("BACKGROUND_HIGH", StringComparer.Ordinal) ||
            result.RejectReasons.Contains("BACKGROUND_LOW", StringComparer.Ordinal) ||
            result.BackgroundTrendResidualPercent > settings.MaxBackgroundIncreasePercent ||
            result.BackgroundTrendResidualPercent < -settings.MaxBackgroundDecreasePercent) return TrendInterpretationKind.AbruptAnomaly;
        return TrendInterpretationKind.GradualChange;
    }

    private static double Combine(double[] scores, double worstWeight) {
        var worst = scores.Min();
        var average = scores.Average();
        return Clamp(worst * worstWeight + average * (1.0 - worstWeight), 0, 100);
    }

    private static double ScoreUpper(double value, double threshold) {
        if (!double.IsFinite(value) || !double.IsFinite(threshold) || threshold <= 0) return 100;
        if (value <= threshold * 0.5) return 100;
        if (value <= threshold) {
            return 100 - 50 * ((value - threshold * 0.5) / (threshold * 0.5));
        }
        if (value >= threshold * 2) return 0;
        return 50 - 50 * ((value - threshold) / threshold);
    }

    private static double ScoreBetween(double value, double normalThreshold, double hardThreshold) {
        if (double.IsNaN(value)) return 100;
        if (value <= normalThreshold) return 100;
        if (hardThreshold <= normalThreshold) return value >= hardThreshold ? 0 : 100;
        if (value >= hardThreshold) return 0;
        return 100 * (1 - ((value - normalThreshold) / (hardThreshold - normalThreshold)));
    }

    private static double Clamp(double value, double min, double max) => value < min ? min : value > max ? max : value;
}
