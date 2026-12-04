using NINA.Plugin.QualitySessionMeter.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace NINA.Plugin.QualitySessionMeter.Core;

/// <summary>
/// Compares each frame's star width with the sharpest frames of the same session. The rolling shape
/// references follow a slow change, so a target that sinks all night never looks wider than "recent".
/// </summary>
public sealed class StarSizeReferenceEngine {
    public const int MinimumReferenceFrames = 4;
    // With fewer earlier frames the low quantile is the single sharpest one, too little to reject a frame on.
    public const int MinimumRejectFrames = 7;
    private const int Retained = 2400;
    private const double SharpQuantile = .15;
    private sealed record Entry(DateTime Time, double Fwhm);
    private readonly Dictionary<BaselineKey, List<Entry>> history = new();

    public ImageEvidence Compare(BaselineKey context, ImageEvidence evidence, DateTime time) {
        // An unreliable star sample can report any width; only a complete shape measurement counts.
        if (!evidence.Available || !(evidence.FwhmPixels > 0) || !double.IsFinite(evidence.FwhmPixels)) return evidence;
        // The optics are the same on both sides of the meridian.
        var key = context with { PierSide = "" };
        if (!history.TryGetValue(key, out var entries)) history[key] = entries = new List<Entry>();
        // The reference belongs to the whole session, however long. A pause of six hours starts a new one.
        if (entries.Count > 0 && time - entries[^1].Time > TimeSpan.FromHours(6)) entries.Clear();
        var prior = entries.Where(e => e.Time < time).Select(e => e.Fwhm).Order().ToArray();
        entries.Add(new Entry(time, evidence.FwhmPixels));
        if (entries.Count > Retained) entries.RemoveRange(0, entries.Count - Retained);
        if (prior.Length < MinimumReferenceFrames) return evidence with { StarSizeReferenceFrames = prior.Length };
        // A low quantile rather than the minimum: one lucky frame is not the session's sharpness.
        double sharpest = prior[(int)(prior.Length * SharpQuantile)];
        return (evidence with { StarSizeReference = sharpest, StarSizeRatio = evidence.FwhmPixels / sharpest, StarSizeReferenceFrames = prior.Length }).WithStarSizeDetail();
    }

    public void Clear() => history.Clear();
}
