using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using System.Windows.Media.Imaging;

namespace NINA.Plugin.QualitySessionMeter.Models;

public sealed record ImageEvidence {
    public bool Attempted { get; init; }
    public bool Available { get; init; }
    public int Stars { get; init; }
    public double AxisRatio { get; init; } = double.NaN;
    public double ElongatedFraction { get; init; } = double.NaN;
    public double TailStrength { get; init; } = double.NaN;
    public double DoublePeakStrength { get; init; } = double.NaN;
    public double MedianFlux { get; init; } = double.NaN;
    public double ElapsedMilliseconds { get; init; }
    public StarShapeLimits Limits { get; init; } = new();
    public string PreviewPngBase64 { get; init; } = "";
    public string Detail { get; init; } = "Stellar analysis not run.";
    public double FwhmPixels { get; init; } = double.NaN;
    public double RelativeFlux { get; init; } = double.NaN;
    public double RelativeFluxUpperBound { get; init; } = double.NaN;
    public double MinimumSessionSignalPercent { get; init; } = double.NaN;
    public double SessionRelativeFlux { get; init; } = double.NaN;
    public double SessionFluxUpperBound { get; init; } = double.NaN;
    public bool SignalTrendUsed { get; init; }
    public double SignalTrendPercentPerHour { get; init; } = double.NaN;
    public int MatchedStars { get; init; }
    public int ReferenceFrames { get; init; }
    public double ReferenceAgeMinutes { get; init; } = double.NaN;
    public int SampleWidth { get; init; }
    public int SampleHeight { get; init; }
    public int PixelsPerSample { get; init; } = 1;
    public int SourceWidth { get; init; }
    public int SourceHeight { get; init; }
    public string PierSide { get; init; } = "";
    public PhotometryState PhotometryState { get; init; }
    public int ExpectedReferenceStars { get; init; }
    public int MissingReferenceStars { get; init; }
    public double AffectedStarFraction { get; init; } = double.NaN;
    public double LowerQuartileRelativeFlux { get; init; } = double.NaN;
    public int PhotometryRegionsMeasured { get; init; }
    public int PhotometryRegionsExpected { get; init; }
    public bool PhotometryCoverageReliable { get; init; }
    public bool SpatialSignalInconsistent { get; init; }
    public double RegionalSignalMinimum { get; init; } = double.NaN;
    public double RegionalSignalUpperMinimum { get; init; } = double.NaN;
    public StellarRegionEvidence[] Regions { get; init; } = Array.Empty<StellarRegionEvidence>();
    public BackgroundTileEvidence[] BackgroundGrid { get; init; } = Array.Empty<BackgroundTileEvidence>();
    public double FwhmRatio { get; init; } = double.NaN;
    public int VerifiedRegions { get; init; }
    public int CompromisedRegions { get; init; }
    public int RawCompromisedRegions { get; init; }
    public int StableOpticalRegions { get; init; }
    public bool ShapeReferenceVerified { get; init; }
    public DateTime ShapeTimestampUtc { get; init; }
    public double WorstRegionEccentricity { get; init; } = double.NaN;
    public bool ExtendedAttempted { get; init; }
    public bool ExtendedAvailable { get; init; }
    public bool GuideSearchCovered { get; init; }
    public double SearchRadiusArcsec { get; init; } = double.NaN;
    public double RemotePeakStrength { get; init; } = double.NaN;
    public double RemotePeakSupport { get; init; } = double.NaN;
    public double RemotePeakDistancePixels { get; init; } = double.NaN;
    public string ExtendedPreviewPngBase64 { get; init; } = "";
    [JsonIgnore] public StarObservation[] Catalog { get; init; } = Array.Empty<StarObservation>();
    // Glow around the brightest saturated star, as outer-ring over inner-ring light.
    public bool HaloMeasured { get; init; }
    public double HaloIndex { get; init; } = double.NaN;
    public double HaloReferenceIndex { get; init; } = double.NaN;
    public double HaloRatio { get; init; } = double.NaN;
    public int HaloReferenceFrames { get; init; }
    public bool HaloSignificant { get; init; }
    // Kept so the first frames of a session can be judged once enough of them exist.
    [JsonIgnore] public double HaloInnerGlow { get; init; } = double.NaN;
    [JsonIgnore] public double HaloOuterGlow { get; init; } = double.NaN;
    [JsonIgnore] public double HaloNoise { get; init; } = double.NaN;
    [JsonIgnore] public double HaloStarX { get; init; } = double.NaN;
    [JsonIgnore] public double HaloStarY { get; init; } = double.NaN;
    public bool HaloComparable => HaloMeasured && double.IsFinite(HaloRatio);
    // Star width against the sharpest frames of the same session.
    public double StarSizeReference { get; init; } = double.NaN;
    public double StarSizeRatio { get; init; } = double.NaN;
    public int StarSizeReferenceFrames { get; init; }
    public bool StarSizeComparable => double.IsFinite(StarSizeRatio) && StarSizeRatio > 0;
    // (Star signal to noise / star width)², against the best frames of the same target.
    public double SignalWeight { get; init; } = double.NaN;
    public double SignalWeightReference { get; init; } = double.NaN;
    public double SignalWeightRatio { get; init; } = double.NaN;
    public int SignalWeightReferenceFrames { get; init; }
    public bool SignalWeightComparable => double.IsFinite(SignalWeightRatio) && SignalWeightRatio > 0;
    public bool RemotePeakConfirmed => ExtendedAvailable && RemotePeakStrength >= Limits.MaxRemotePeakPercent / 100 && RemotePeakSupport >= Limits.DeformedFraction;
    public bool PhotometryAvailable => ReferenceFrames >= 2 && MatchedStars >= 20 && double.IsFinite(RelativeFlux) && RelativeFlux >= 0;
    public double Eccentricity => AxisRatio >= 1 ? Math.Sqrt(1 - 1 / (AxisRatio * AxisRatio)) : double.NaN;
    public bool Compromised => Available && ((Eccentricity >= Limits.MaxEccentricity && ElongatedFraction >= Limits.DeformedFraction)
        || TailStrength >= Limits.MaxTailPercent / 100 || DoublePeakStrength >= Limits.MaxDoublePeakPercent / 100 || RemotePeakConfirmed);
    public bool HasRescueMargin => Available && !Compromised && Eccentricity < Limits.RescueMaxEccentricity;
    // A guiding error moves every star of the frame the same way. One corner slightly over the limit, beside a clean
    // centre and clean other corners, is the optics. A larger excess or a tail there still needs earlier frames as proof.
    // Corners are held to 0.60 at most: a stricter limit is a wish for the centre, few telescopes meet it at the edge.
    private const double OneCornerAllowance = .06, StrictestCorner = .60;
    public bool FieldIsClean {
        get {
            if (CompromisedRegions == 0) return true;
            if (!HasRescueMargin || VerifiedRegions < 5 || Regions.Length < 5) return false;
            double limit = Math.Max(Limits.MaxEccentricity, StrictestCorner);
            bool Marked(StellarRegionEvidence r) => r.TailStrength >= Limits.MaxTailPercent / 100 || r.DoublePeakStrength >= Limits.MaxDoublePeakPercent / 100;
            var bad = Regions.Where(r => r.RegionId > 0 && r.ShapeAvailable && (r.Eccentricity >= limit || Marked(r))).ToArray();
            return bad.Length <= 1 && bad.All(r => !Marked(r) && r.Eccentricity < limit + OneCornerAllowance);
        }
    }
    public bool HasExtendedRescueEvidence => HasRescueMargin && ExtendedAvailable && GuideSearchCovered && VerifiedRegions >= 4 && FieldIsClean
        && (WorstRegionEccentricity < Limits.MaxEccentricity || ShapeReferenceVerified || (CompromisedRegions > 0 && FieldIsClean)) && TailStrength < Limits.MaxTailPercent / 200
        && DoublePeakStrength < Limits.MaxDoublePeakPercent / 200;
    public string Summary => !Available ? "Not measured" : Compromised ? "Distorted stars" : HasRescueMargin ? "Round stars" : "Borderline star shapes";
    public string ExtendedCaption => ExtendedAvailable ? "Extended profile · enhanced contrast" : "";
    public string PreviewCaption => !Available ? "" : "Median profile (left) · 6 sample stars (right) · enhanced contrast";
    [JsonIgnore]
    public BitmapSource Preview => Decode(PreviewPngBase64);
    [JsonIgnore] public BitmapSource ExtendedPreview => Decode(ExtendedPreviewPngBase64);
    private static BitmapSource Decode(string png) {
            if (string.IsNullOrEmpty(png)) return null;
            try {
                using var stream = new MemoryStream(Convert.FromBase64String(png));
                var bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = stream; bitmap.EndInit(); bitmap.Freeze(); return bitmap;
            } catch (Exception ex) when (ex is FormatException or IOException or NotSupportedException) { return null; }
    }
    /// <summary>
    /// Keeps the shape verdict measured at capture when only the signal comparison is repeated.
    /// A retrospective comparison has no earlier shape references, so it cannot confirm it again.
    /// </summary>
    public ImageEvidence WithShapeVerdictFrom(ImageEvidence captured) {
        if (captured == null) return this;
        var regions = Regions.Select(region => {
            var source = captured.Regions.FirstOrDefault(r => r.RegionId == region.RegionId);
            return source == null ? region : region with {
                ShapeReferenceFrames = source.ShapeReferenceFrames, ShapeReferenceEccentricity = source.ShapeReferenceEccentricity,
                ShapeReferenceScatter = source.ShapeReferenceScatter, StableOpticalElongation = source.StableOpticalElongation
            };
        }).ToArray();
        return this with {
            Regions = regions, ShapeReferenceVerified = captured.ShapeReferenceVerified, StableOpticalRegions = captured.StableOpticalRegions,
            CompromisedRegions = captured.CompromisedRegions, RawCompromisedRegions = captured.RawCompromisedRegions
        };
    }

    /// <summary>The glow sentence of the detail text. A repeated signal comparison rebuilds the text without it.</summary>
    public ImageEvidence WithHaloDetail() {
        const string marker = " Bright-star glow ";
        if (!HaloComparable || Detail.Contains(marker, StringComparison.Ordinal)) return this;
        return this with { Detail = Detail + $"{marker}{HaloRatio:0.0}× clean level." };
    }

    public ImageEvidence WithStarSizeDetail() {
        const string marker = " Star width ";
        if (!StarSizeComparable || Detail.Contains(marker, StringComparison.Ordinal)) return this;
        return this with { Detail = Detail + $"{marker}{StarSizeRatio:0.00} times the session's sharpest." };
    }

    public ImageEvidence WithSignalWeightDetail() {
        const string marker = " Signal weight ";
        if (!SignalWeightComparable || Detail.Contains(marker, StringComparison.Ordinal)) return this;
        return this with { Detail = Detail + $"{marker}{SignalWeightRatio * 100:0}% of the target's best." };
    }

    public double Quality => !Available ? double.NaN : Math.Clamp(100 - Math.Max(
        Math.Max(0, AxisRatio - 1.10) * 180, Math.Max(0, TailStrength - 0.003) * 2200), 0, 100);
}

public sealed record ImageSample(float[] Pixels, int Width, int Height) {
    public int PixelsPerSample { get; init; } = 1;
    public double ArcsecPerSample { get; init; } = double.NaN;
    public ImageSample[] OuterFields { get; init; } = Array.Empty<ImageSample>();
    public int SourceWidth { get; init; }
    public int SourceHeight { get; init; }
    public BackgroundTileEvidence[] BackgroundGrid { get; init; } = Array.Empty<BackgroundTileEvidence>();
    public BrightStarGlow[] BrightStars { get; init; } = Array.Empty<BrightStarGlow>();
}

/// <summary>Light above the far sky in two rings around one saturated star, in source-pixel coordinates.</summary>
public sealed record BrightStarGlow(double X, double Y, int SaturatedSamples, double InnerGlow, double OuterGlow, double Sky) {
    public double Index => InnerGlow > 0 ? OuterGlow / InnerGlow : double.NaN;
}

public sealed record StarObservation(double X, double Y, double Flux, double Peak, double Fwhm,
    double FluxUncertainty = double.NaN, bool WasForcedMeasurement = false, bool Saturated = false);

public enum PhotometryState { NotMeasured, ReferenceLearning, Reliable, SpatiallyVariable, InsufficientMatches }

public sealed record StellarRegionEvidence {
    public int RegionId { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public int PixelsPerSample { get; init; } = 1;
    public double Background { get; init; } = double.NaN;
    public double Noise { get; init; } = double.NaN;
    public bool ShapeAvailable { get; init; }
    public bool ShapeCompromised { get; init; }
    public double Eccentricity { get; init; } = double.NaN;
    public double TailStrength { get; init; } = double.NaN;
    public double DoublePeakStrength { get; init; } = double.NaN;
    public double ElongatedFraction { get; init; } = double.NaN;
    public int ShapeReferenceFrames { get; init; }
    public double ShapeReferenceEccentricity { get; init; } = double.NaN;
    public double ShapeReferenceScatter { get; init; } = double.NaN;
    public bool StableOpticalElongation { get; init; }
    public double FwhmPixels { get; init; } = double.NaN;
    public PhotometryState PhotometryState { get; init; }
    public double RelativeFlux { get; init; } = double.NaN;
    public double RelativeFluxUpperBound { get; init; } = double.NaN;
    public double SessionRelativeFlux { get; init; } = double.NaN;
    public double SessionFluxUpperBound { get; init; } = double.NaN;
    public double LowerQuartileRelativeFlux { get; init; } = double.NaN;
    public double AffectedStarFraction { get; init; } = double.NaN;
    public int MatchedStars { get; init; }
    public int ExpectedReferenceStars { get; init; }
    public int MissingReferenceStars { get; init; }
    public int ReferenceFrames { get; init; }
    public double ReferenceAgeMinutes { get; init; } = double.NaN;
    public bool SignalTrendUsed { get; init; }
    public double SignalTrendPercentPerHour { get; init; } = double.NaN;
    [JsonIgnore] public StarObservation[] Catalog { get; init; } = Array.Empty<StarObservation>();
    [JsonIgnore] public bool PhotometryAvailable => ReferenceFrames >= 2 && MatchedStars >= 20 && double.IsFinite(RelativeFlux);
}

public sealed record BackgroundTileEvidence(int TileId, double X, double Y, double Median, double Noise, int Samples);

public sealed record StarShapeLimits {
    public int TargetStars { get; init; } = 100;
    public int MinimumStars { get; init; } = 20;
    public double MaxEccentricity { get; init; } = 0.60;
    // Rescue requires stronger evidence than merely not exceeding the damage threshold.
    public double RescueMaxEccentricity => Math.Max(0, MaxEccentricity - 0.05);
    public double DeformedFraction { get; init; } = 0.60;
    public double MaxTailPercent { get; init; } = 2;
    public double MaxDoublePeakPercent { get; init; } = 8;
    public double MaxRemotePeakPercent { get; init; } = .5;
}
