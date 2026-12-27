using NINA.Plugin.QualitySessionMeter.Models;
using System;
using System.Collections.Generic;

namespace NINA.Plugin.QualitySessionMeter.Core;

/// <summary>
/// Scattered light around the brightest saturated stars of the whole frame. Thin cloud, fog and dew
/// move starlight from the core into a wide glow before ordinary field stars lose measurable signal.
/// </summary>
public static class BrightStarGlowMeter {
    private const ushort Saturation = 58000;
    private const int Bin = 96;
    private const int ClusterRadius = 150;
    private const int MinimumSaturatedSamples = 6;
    // More saturated samples than this is an overexposed frame, not a star field.
    private const int MaximumSaturatedSamples = 200000;

    public static BrightStarGlow[] Measure(ushort[] pixels, int width, int height, bool bayer, int maximum = 3) {
        if (pixels == null || width < 256 || height < 256 || (long)width * height > pixels.Length) return Array.Empty<BrightStarGlow>();
        int columns = width / Bin + 1, rows = height / Bin + 1;
        var counts = new int[columns * rows];
        var hits = new List<int>();
        for (int y = 0; y < height - 1; y += 2) {
            int row = y * width;
            for (int x = 0; x < width - 1; x += 2) {
                // Two neighbours cover two Bayer colours; a narrowband star may saturate only one.
                if (pixels[row + x] < Saturation && pixels[row + x + 1] < Saturation) continue;
                if (hits.Count >= MaximumSaturatedSamples) return Array.Empty<BrightStarGlow>();
                hits.Add(row + x);
                counts[(y / Bin) * columns + x / Bin]++;
            }
        }

        var stars = new List<BrightStarGlow>();
        var used = new bool[hits.Count];
        while (stars.Count < maximum) {
            int best = -1;
            for (int i = 0; i < counts.Length; i++) if (counts[i] > 0 && (best < 0 || counts[i] > counts[best])) best = i;
            if (best < 0) break;
            double cx = best % columns * Bin + Bin / 2.0, cy = best / columns * Bin + Bin / 2.0;
            // Two passes: the bin centre finds the cluster, its own centroid then collects all of it.
            int samples = 0;
            for (int pass = 0; pass < 2; pass++) {
                double sx = 0, sy = 0; samples = 0;
                for (int i = 0; i < hits.Count; i++) {
                    if (used[i]) continue;
                    int x = hits[i] % width, y = hits[i] / width;
                    if (Math.Abs(x - cx) > ClusterRadius || Math.Abs(y - cy) > ClusterRadius) continue;
                    sx += x; sy += y; samples++;
                }
                if (samples == 0) break;
                cx = sx / samples; cy = sy / samples;
            }
            for (int i = 0; i < hits.Count; i++) {
                if (used[i]) continue;
                int x = hits[i] % width, y = hits[i] / width;
                if (Math.Abs(x - cx) > ClusterRadius || Math.Abs(y - cy) > ClusterRadius) continue;
                used[i] = true;
                counts[(y / Bin) * columns + x / Bin]--;
            }
            if (samples == 0) { counts[best] = 0; continue; }
            if (samples < MinimumSaturatedSamples) continue;
            var glow = MeasureStar(pixels, width, height, bayer, cx, cy, samples);
            if (glow != null) stars.Add(glow);
        }
        return stars.ToArray();
    }

    private static BrightStarGlow MeasureStar(ushort[] pixels, int width, int height, bool bayer, double cx, double cy, int samples) {
        // Radii validated on a 6248 x 4176 sensor; smaller sensors keep the same proportions.
        // Below half size the inner ring would start inside an ordinary soft star.
        double scale = Math.Clamp(Math.Min(width, height) / 4176.0, .5, 1);
        double innerFrom = 20 * scale, innerTo = 40 * scale, outerFrom = 100 * scale, outerTo = 240 * scale, farFrom = 600 * scale, farTo = 680 * scale;
        int step = bayer ? 2 : 1;
        var inner = new List<float>(); var outer = new List<float>(); var far = new List<float>();
        int reach = (int)Math.Ceiling(farTo);
        int y0 = Math.Max(0, ((int)cy - reach) / step * step), y1 = Math.Min(height - step, (int)cy + reach);
        int x0 = Math.Max(0, ((int)cx - reach) / step * step), x1 = Math.Min(width - step, (int)cx + reach);
        double innerFrom2 = innerFrom * innerFrom, innerTo2 = innerTo * innerTo, outerFrom2 = outerFrom * outerFrom, outerTo2 = outerTo * outerTo,
            farFrom2 = farFrom * farFrom, farTo2 = farTo * farTo;
        for (int y = y0; y <= y1; y += step) {
            double dy = y - cy, dy2 = dy * dy;
            if (dy2 > farTo2) continue;
            int row = y * width;
            for (int x = x0; x <= x1; x += step) {
                double dx = x - cx, r2 = dx * dx + dy2;
                List<float> ring;
                if (r2 >= innerFrom2 && r2 <= innerTo2) ring = inner;
                else if (r2 >= outerFrom2 && r2 <= outerTo2) ring = outer;
                else if (r2 >= farFrom2 && r2 <= farTo2) ring = far;
                else continue;
                int p = row + x;
                ring.Add(bayer ? (pixels[p] + pixels[p + 1] + pixels[p + width] + pixels[p + width + 1]) / 4f : pixels[p]);
            }
        }
        // A star near the frame edge loses part of its rings; a ring cut by more than 40% is not comparable.
        double cell = step * step;
        if (inner.Count < .6 * Math.PI * (innerTo2 - innerFrom2) / cell || outer.Count < .6 * Math.PI * (outerTo2 - outerFrom2) / cell
            || far.Count < .3 * Math.PI * (farTo2 - farFrom2) / cell) return null;
        inner.Sort(); outer.Sort(); far.Sort();
        double sky = (far[(far.Count - 1) / 2] + far[far.Count / 2]) / 2.0;
        // The lower quartile of a ring ignores diffraction spikes, field stars and nebulosity.
        return new BrightStarGlow(cx, cy, samples, inner[inner.Count / 4] - sky, outer[outer.Count / 4] - sky, sky);
    }
}
