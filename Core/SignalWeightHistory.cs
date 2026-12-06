using NINA.Plugin.QualitySessionMeter.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace NINA.Plugin.QualitySessionMeter.Core;

/// <summary>
/// The best signal weights of each target, kept between nights so a whole night under a worse sky is measured
/// against the target's good nights, the way a stack of all nights weighs it.
/// </summary>
public sealed class SignalWeightHistory {
    public sealed record Sample(DateTime TimeUtc, double Weight, double ArcsecPerPixel);
    // Seven per night let one good night alone allow a rejection on the next night's first frame.
    private const int KeptPerNight = 7;
    private const int KeptNights = 120;
    private static readonly TimeSpan KeptFor = TimeSpan.FromDays(365);
    // A different telescope on the same camera changes the image scale; its frames are not comparable.
    private const double ScaleTolerance = 0.05;
    private readonly object gate = new();
    private readonly string path;
    private Dictionary<string, List<Sample>> best;

    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NINA", "QualitySessionMeter", "SignalWeightHistory.json");
    public static SignalWeightHistory Shared { get; } = new(DefaultPath);

    /// <param name="path">The file to keep the history in, or null to keep it in memory only.</param>
    public SignalWeightHistory(string path = null) => this.path = path;

    // Camera name, offset and readout mode differ between a live capture and a FITS header of the same frame.
    public static string KeyOf(BaselineKey key) => string.Join("|", (key.Target ?? "").Trim().ToUpperInvariant(), (key.Filter ?? "").Trim().ToUpperInvariant(),
        key.ExposureSeconds.ToString("R", CultureInfo.InvariantCulture), key.Gain, $"{key.BinX}x{key.BinY}", $"{key.ImageWidth}x{key.ImageHeight}");

    /// <summary>The saved frames of the same target and scale taken within <paramref name="days"/> of <paramref name="timeUtc"/>.</summary>
    public IReadOnlyList<Sample> Best(BaselineKey key, double arcsecPerPixel, DateTime timeUtc, double days) {
        lock (gate) {
            Load();
            if (!best.TryGetValue(KeyOf(key), out var list)) return Array.Empty<Sample>();
            var window = TimeSpan.FromDays(Math.Max(0, days));
            return list.Where(s => SameScale(s.ArcsecPerPixel, arcsecPerPixel) && (s.TimeUtc - timeUtc).Duration() <= window).ToArray();
        }
    }

    public int Targets { get { lock (gate) { Load(); return best.Count; } } }

    public void Record(BaselineKey key, DateTime timeUtc, double weight, double arcsecPerPixel) {
        if (!(weight > 0) || !double.IsFinite(weight)) return;
        lock (gate) {
            Load();
            string name = KeyOf(key);
            if (!best.TryGetValue(name, out var list)) best[name] = list = new List<Sample>();
            long second = timeUtc.Ticks / TimeSpan.TicksPerSecond;
            list.RemoveAll(s => s.TimeUtc.Ticks / TimeSpan.TicksPerSecond == second);
            list.Add(new Sample(timeUtc, weight, arcsecPerPixel));
            var newest = list.Max(s => s.TimeUtc);
            var kept = list.Where(s => newest - s.TimeUtc <= KeptFor)
                .GroupBy(s => Night(s.TimeUtc)).OrderByDescending(g => g.Key).Take(KeptNights)
                .SelectMany(g => g.OrderByDescending(s => s.Weight).Take(KeptPerNight))
                .OrderByDescending(s => s.Weight).ToList();
            best[name] = kept;
            Save();
        }
    }

    public void Forget() { lock (gate) { best = new(); Save(); } }

    // Groups frames by night for storage only: an evening and the morning after share a date once 12 hours are taken off UTC.
    private static DateTime Night(DateTime timeUtc) => timeUtc.AddHours(-12).Date;

    private static bool SameScale(double saved, double now) =>
        !(saved > 0) || !(now > 0) || Math.Abs(saved - now) <= ScaleTolerance * now;

    private void Load() {
        if (best != null) return;
        best = new();
        if (path == null || !File.Exists(path)) return;
        try { best = JsonSerializer.Deserialize<Dictionary<string, List<Sample>>>(File.ReadAllText(path)) ?? new(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { best = new(); }
    }

    private void Save() {
        if (path == null) return;
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(best));
            File.Move(temp, path, true);
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
