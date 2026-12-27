using System;

namespace NINA.Plugin.QualitySessionMeter.Models;

public sealed class FrameQualityInput {
    public int FrameIndex { get; init; }
    public DateTime TimestampUtc { get; init; }
    public string OriginalPath { get; init; }
    public string Target { get; init; }
    public string Filter { get; init; }
    public double ExposureSeconds { get; init; }
    public int Gain { get; init; }
    public int BinX { get; init; }
    public int BinY { get; init; }
    public string Camera { get; init; }
    public int CameraOffset { get; init; } = -1;
    public int ReadoutModeIndex { get; init; } = -1;
    public string PierSide { get; init; } = "";
    public double AltitudeDegrees { get; init; } = double.NaN;
    public int ImageWidth { get; init; }
    public int ImageHeight { get; init; }
    public int StarCount { get; init; } = -1;
    public double BackgroundMedian { get; init; } = double.NaN;
    public BaselineSnapshot Baseline { get; init; }
    public GuideExposureMetrics Guide { get; init; }
    /// <summary>False for a mount that is not guided: missing guide data is then normal.</summary>
    public bool GuideExpected { get; init; } = true;
    public ImageEvidence ImageEvidence { get; init; }

    public FrameQualityInput WithBaseline(BaselineSnapshot baseline, ImageEvidence evidence = null) => new() {
        FrameIndex = FrameIndex, TimestampUtc = TimestampUtc, OriginalPath = OriginalPath, Target = Target, Filter = Filter,
        ExposureSeconds = ExposureSeconds, Gain = Gain, BinX = BinX, BinY = BinY, Camera = Camera, StarCount = StarCount,
        CameraOffset = CameraOffset, ReadoutModeIndex = ReadoutModeIndex, PierSide = PierSide, AltitudeDegrees = AltitudeDegrees,
        ImageWidth = ImageWidth, ImageHeight = ImageHeight,
        BackgroundMedian = BackgroundMedian, Baseline = baseline, Guide = Guide, GuideExpected = GuideExpected, ImageEvidence = evidence ?? ImageEvidence
    };
}
