using NINA.Plugin.QualitySessionMeter.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace NINA.Plugin.QualitySessionMeter.Core;

/// <summary>
/// Compares each frame's signal to noise with the best frames of the same session. The rolling references follow a
/// slow change, so a target that sinks into a brighter, thicker sky never looks worse than the frames just before it.
/// </summary>
public sealed class SignalToNoiseReferenceEngine {
    public const int MinimumReferenceFrames = 4;
    // Four to six earlier frames give a reference, but a wrong one of them still moves it too much to reject a frame on.
    public const int MinimumRejectFrames = 7;
    private const int Retained = 2400;
    private const int BestCount = 5;
    private sealed record Entry(DateTime Time, double Value);
    private readonly Dictionary<BaselineKey, List<Entry>> history = new();

    public ImageEvidence Compare(BaselineKey context, ImageEvidence evidence, DateTime time) {
        if (!evidence.Available || !(evidence.MedianFlux > 0) || !double.IsFinite(evidence.MedianFlux)) return evidence;
        double noise = evidence.Regions.FirstOrDefault(r => r.RegionId == 0)?.Noise ?? double.NaN;
        if (!(noise > 0) || !double.IsFinite(noise)) return evidence;
        double value = evidence.MedianFlux / noise;
        // The sky is the same on both sides of the meridian.
        var key = context with { PierSide = "" };
        if (!history.TryGetValue(key, out var entries)) history[key] = entries = new List<Entry>();
        // The reference belongs to the whole session, however long. A pause of six hours starts a new one.
        if (entries.Count > 0 && time - entries[^1].Time > TimeSpan.FromHours(6)) entries.Clear();
        var prior = entries.Where(e => e.Time < time).Select(e => e.Value).OrderDescending().ToArray();
        entries.Add(new Entry(time, value));
        if (entries.Count > Retained) entries.RemoveRange(0, entries.Count - Retained);
        if (prior.Length < MinimumReferenceFrames) return evidence with { SignalToNoise = value, SignalToNoiseReferenceFrames = prior.Length };
        // The median of the five best: one lucky frame is not the session's best, and cloudy frames cannot lower it.
        int count = Math.Min(BestCount, prior.Length);
        double best = count % 2 == 1 ? prior[count / 2] : (prior[count / 2 - 1] + prior[count / 2]) / 2;
        return (evidence with { SignalToNoise = value, SignalToNoiseReference = best, SignalToNoiseRatio = value / best, SignalToNoiseReferenceFrames = prior.Length })
            .WithSignalToNoiseDetail();
    }

    public void Clear() => history.Clear();
}
