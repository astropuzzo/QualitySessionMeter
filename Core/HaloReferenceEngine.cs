using NINA.Plugin.QualitySessionMeter.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace NINA.Plugin.QualitySessionMeter.Core;

/// <summary>
/// Compares each frame's bright-star glow with the clean level of the same star in the same context.
/// The clean level is a low quantile of earlier frames: a halo only ever raises the index, so a
/// slow build-up cannot drag the reference along the way a rolling median would.
/// </summary>
public sealed class HaloReferenceEngine {
    public const int MinimumReferenceFrames = 4;
    // With fewer earlier frames the low quantile is the single cleanest one, too little to reject a frame on.
    public const int MinimumRejectFrames = 7;
    private const int Retained = 2400;
    private const double CleanQuantile = .15;
    private const double SoftStars = 1.5;
    private sealed record Entry(DateTime Time, string Side, double X, double Y, double Index);
    private readonly Dictionary<BaselineKey, List<Entry>> history = new();

    public ImageEvidence Compare(BaselineKey context, ImageSample sample, ImageEvidence evidence, DateTime time) {
        if (sample == null || sample.BrightStars.Length == 0) return evidence;
        double noise = LocalPixelBackground.MedianOf(sample.BackgroundGrid.Select(t => t.Noise).Where(v => v > 0));
        if (!double.IsFinite(noise)) noise = evidence.Regions.FirstOrDefault(r => r.RegionId == 0)?.Noise ?? double.NaN;
        if (!double.IsFinite(noise)) noise = 0;
        // The inner glow must stand clear of the sky, or the index is a ratio of noise.
        var usable = sample.BrightStars.Where(s => double.IsFinite(s.Index) && s.InnerGlow >= Math.Max(100, 4 * noise)).ToArray();
        if (usable.Length == 0) return evidence;

        // A meridian flip keeps the star and its glow; only its place on the sensor turns by 180 degrees.
        string side = context.PierSide ?? "";
        var key = context with { PierSide = "" };
        if (!history.TryGetValue(key, out var entries)) history[key] = entries = new List<Entry>();
        // The reference belongs to the whole session, however long. A pause of six hours starts a new one.
        if (entries.Count > 0 && time - entries[^1].Time > TimeSpan.FromHours(6)) entries.Clear();
        // Dither moves the star a few pixels; a different star is far away.
        double tolerance = Math.Max(60, .04 * Math.Min(sample.SourceWidth, sample.SourceHeight));
        double[] Prior(BrightStarGlow star) {
            bool Flipped(Entry e) => !string.Equals(e.Side, side, StringComparison.OrdinalIgnoreCase);
            var same = entries.Where(e => {
                if (e.Time >= time) return false;
                double x = Flipped(e) ? sample.SourceWidth - e.X : e.X, y = Flipped(e) ? sample.SourceHeight - e.Y : e.Y;
                return Math.Abs(x - star.X) <= tolerance && Math.Abs(y - star.Y) <= tolerance;
            }).ToArray();
            // The star sits elsewhere on the sensor after a flip and its clean index shifts a little.
            // Frames from the other side only stand in until this side has enough of its own.
            var thisSide = same.Where(e => !Flipped(e)).ToArray();
            return (thisSide.Length >= MinimumReferenceFrames ? thisSide : same).Select(e => e.Index).Order().ToArray();
        }
        var chosen = usable.OrderByDescending(s => Math.Min(Prior(s).Length, MinimumReferenceFrames)).ThenByDescending(s => s.InnerGlow).First();
        var prior = Prior(chosen);

        // Soft or distorted stars fill the inner ring and lower the index, which would make later clean frames look like halos.
        bool trustworthy = !evidence.Compromised && !(evidence.StarSizeRatio >= SoftStars);
        if (trustworthy) foreach (var star in usable) entries.Add(new Entry(time, side, star.X, star.Y, Math.Max(0, star.Index)));
        if (entries.Count > Retained) entries.RemoveRange(0, entries.Count - Retained);

        double index = Math.Max(0, chosen.Index);
        if (prior.Length < MinimumReferenceFrames)
            return Glow(evidence, chosen, noise) with { HaloMeasured = true, HaloIndex = index, HaloReferenceFrames = prior.Length };
        double reference = CleanLevel(prior);
        bool significant = IsSignificant(chosen.InnerGlow, chosen.OuterGlow, noise, reference);
        return (Glow(evidence, chosen, noise) with {
            HaloMeasured = true, HaloIndex = index, HaloReferenceIndex = reference, HaloRatio = index / reference,
            HaloReferenceFrames = prior.Length, HaloSignificant = significant
        }).WithHaloDetail();
    }

    // A faint star yields a noisy ratio. The glow itself must also exceed the sky noise.
    internal static bool IsSignificant(double inner, double outer, double noise, double reference) => outer - reference * inner >= Math.Max(8, .4 * noise);
    /// <summary>The level of a clean star among these frames.</summary>
    internal static double CleanLevel(IEnumerable<double> indices) {
        var sorted = indices.Order().ToArray();
        return Math.Max(1e-4, sorted[(int)(sorted.Length * CleanQuantile)]);
    }
    private static ImageEvidence Glow(ImageEvidence evidence, BrightStarGlow star, double noise) =>
        evidence with { HaloInnerGlow = star.InnerGlow, HaloOuterGlow = star.OuterGlow, HaloNoise = noise, HaloStarX = star.X, HaloStarY = star.Y };

    public void Clear() => history.Clear();
}
