using System;
using System.Collections.Generic;

namespace NINA.Plugin.QualitySessionMeter.Settings;

/// <summary>Simple shows one choice, how strict QSM is. Expert shows every limit.</summary>
public enum SettingsMode { Simple = 0, Expert = 1 }

public enum Strictness { Tolerant = 0, Balanced = 1, Strict = 2 }

/// <summary>
/// Every limit of every strictness level, in one table. Balanced is also the starting value of each limit in Expert,
/// so the two modes cannot disagree about what "default" means.
/// </summary>
public static class LimitPresets {
    //                                                                          Tolerant Balanced Strict
    private static readonly Dictionary<string, double[]> Table = new(StringComparer.Ordinal) {
        [nameof(QualitySettings.MaxGuideRms)] =                  new[] { 2.5, 1.5, 1.0 },
        [nameof(QualitySettings.ExcursionThreshold)] =           new[] { 3.5, 2.0, 1.5 },
        [nameof(QualitySettings.ExcursionMinimumDuration)] =     new[] { 5.0, 2.0, 2.0 },
        [nameof(QualitySettings.HardExcursionThreshold)] =       new[] { 8.0, 5.0, 3.5 },
        [nameof(QualitySettings.MaxStarLossPercent)] =           new[] { 50.0, 35, 25 },
        [nameof(QualitySettings.MaxBackgroundIncreasePercent)] = new[] { 50.0, 30, 20 },
        [nameof(QualitySettings.MaxMeasuredFluxLossPercent)] =   new[] { 65.0, 50, 35 },
        [nameof(QualitySettings.MaxCloudSignalLossPercent)] =    new[] { 45.0, 35, 25 },
        [nameof(QualitySettings.MinimumSessionSignalPercent)] =  new[] { 25.0, 35, 45 },
        [nameof(QualitySettings.ShapeMaxEccentricity)] =         new[] { .70, .60, .55 },
        [nameof(QualitySettings.ShapeMaxTailPercent)] =          new[] { 3.0, 2, 1.5 },
        [nameof(QualitySettings.ShapeMaxDoublePeakPercent)] =    new[] { 12.0, 8, 6 },
        [nameof(QualitySettings.ShapeMaxRemotePeakPercent)] =    new[] { 1.0, .5, .4 },
        [nameof(QualitySettings.MaxStarSizeRatio)] =             new[] { 2.5, 2.0, 1.7 },
        [nameof(QualitySettings.StarSizeReviewRatio)] =          new[] { 1.8, 1.5, 1.35 },
        [nameof(QualitySettings.MinSignalWeightPercent)] =       new[] { 20.0, 33, 45 },
        [nameof(QualitySettings.SignalWeightReviewPercent)] =    new[] { 33.0, 45, 60 },
        [nameof(QualitySettings.MaxHaloRatio)] =                 new[] { 5.0, 3.0, 2.2 },
        [nameof(QualitySettings.HaloReviewRatio)] =              new[] { 2.5, 2.0, 1.6 },
    };

    // Guide limits written in arcseconds fit a long focal length. On a wide field the same error is a fraction of a pixel,
    // so in Simple mode each limit is at least this many image pixels.
    private static readonly Dictionary<string, double[]> Pixels = new(StringComparer.Ordinal) {
        [nameof(QualitySettings.MaxGuideRms)] =            new[] { 1.5, 1.0, .7 },
        [nameof(QualitySettings.ExcursionThreshold)] =     new[] { 2.2, 1.4, 1.0 },
        [nameof(QualitySettings.HardExcursionThreshold)] = new[] { 5.0, 3.5, 2.5 },
    };

    public static IEnumerable<string> Names => Table.Keys;
    public static bool Contains(string name) => Table.ContainsKey(name);
    public static double Balanced(string name) => Table[name][(int)Strictness.Balanced];

    /// <param name="arcsecPerPixel">The image scale, or NaN when the profile does not give it.</param>
    public static double Value(string name, Strictness strictness, double arcsecPerPixel = double.NaN) {
        double value = Table[name][(int)strictness];
        return arcsecPerPixel > 0 && double.IsFinite(arcsecPerPixel) && Pixels.TryGetValue(name, out var pixels)
            ? Math.Max(value, pixels[(int)strictness] * arcsecPerPixel) : value;
    }

    public static string Title(Strictness strictness) => strictness switch {
        Strictness.Tolerant => "Tolerant",
        Strictness.Strict => "Strict",
        _ => "Balanced"
    };

    public static string Summary(Strictness strictness) => strictness switch {
        Strictness.Tolerant => "Rejects only frames that are clearly ruined. For short nights, poor seeing or a target you rarely get.",
        Strictness.Strict => "Rejects thin veils, faint halos and slightly soft stars too. For long projects with frames to spare.",
        _ => "Rejects frames that would weaken the stack and keeps the rest. A good start for most nights."
    };
}
