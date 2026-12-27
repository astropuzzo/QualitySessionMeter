using NINA.Plugin.QualitySessionMeter.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace NINA.Plugin.QualitySessionMeter.Core;

/// <summary>
/// Compares each frame's signal weight, (star signal to noise / star width)², with the best frames of the same target.
/// The value follows PixInsight's PSF Signal Weight: thin cloud, a brighter sky and soft stars all lower it.
/// </summary>
public sealed class SignalWeightReferenceEngine {
    public const int MinimumReferenceFrames = 4;
    // Four to six earlier frames give a reference, but a wrong one of them still moves it too much to reject a frame on.
    public const int MinimumRejectFrames = 7;
    private const int Retained = 2400;
    private const int BestCount = 5;
    public const double DefaultEarlierNightsDays = 30;
    private sealed record Entry(DateTime Time, double Value);
    private readonly Dictionary<BaselineKey, List<Entry>> history = new();

    public ImageEvidence Compare(BaselineKey context, ImageEvidence evidence, DateTime time, SignalWeightHistory earlierNights = null, double arcsecPerPixel = double.NaN,
        double earlierNightsDays = DefaultEarlierNightsDays) {
        double light = StarLight(evidence);
        if (!evidence.Available || !(light > 0) || !double.IsFinite(light)) return evidence;
        double noise = evidence.Regions.FirstOrDefault(r => r.RegionId == 0)?.Noise ?? double.NaN;
        double width = evidence.FwhmPixels;
        if (!(noise > 0) || !double.IsFinite(noise) || !(width > 0) || !double.IsFinite(width)) return evidence;
        double value = Math.Pow(light / noise / width, 2);
        // The sky is the same on both sides of the meridian.
        var key = context with { PierSide = "" };
        if (!history.TryGetValue(key, out var entries)) history[key] = entries = new List<Entry>();
        // A pause of six hours starts a new session; earlier nights come from the saved history instead.
        if (entries.Count > 0 && time - entries[^1].Time > TimeSpan.FromHours(6)) entries.Clear();
        var merged = new Dictionary<DateTime, double>();
        foreach (var e in earlierNights?.Best(key, arcsecPerPixel, time, earlierNightsDays) ?? Array.Empty<SignalWeightHistory.Sample>())
            if (Second(e.TimeUtc) != Second(time)) merged[Second(e.TimeUtc)] = e.Weight;
        foreach (var e in entries.Where(e => e.Time < time)) merged[Second(e.Time)] = e.Value;
        var prior = merged.Values.OrderDescending().ToArray();
        entries.Add(new Entry(time, value));
        if (entries.Count > Retained) entries.RemoveRange(0, entries.Count - Retained);
        earlierNights?.Record(key, time, value, arcsecPerPixel);
        if (prior.Length < MinimumReferenceFrames) return evidence with { SignalWeight = value, SignalWeightReferenceFrames = prior.Length };
        // The median of the five best: one lucky frame is not the target's best, and cloudy frames cannot lower it.
        double best = BestOf(prior);
        return (evidence with { SignalWeight = value, SignalWeightReference = best, SignalWeightRatio = value / best, SignalWeightReferenceFrames = prior.Length })
            .WithSignalWeightDetail();
    }

    // The whole light of each star, so a wide star is not mistaken for a faint one, and always the same number of the brightest
    // stars, so neither the seeing nor the "Stars to measure" setting changes which part of the sky is weighed.
    private const int WeighedStars = 60;
    private static double StarLight(ImageEvidence evidence) {
        var fluxes = evidence.Catalog.Where(s => !s.WasForcedMeasurement && !s.Saturated && s.Flux > 0).Select(s => s.Flux).OrderDescending().Take(WeighedStars).ToArray();
        return fluxes.Length >= 20 ? LocalPixelBackground.MedianOf(fluxes) : evidence.MedianFlux;
    }

    private static DateTime Second(DateTime time) => new(time.Ticks - time.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);

    internal static double BestOf(IEnumerable<double> weights) => LocalPixelBackground.MedianOf(weights.OrderDescending().Take(BestCount));

    public void Clear() => history.Clear();
}
