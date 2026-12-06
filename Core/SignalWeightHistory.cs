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
    private const int Kept = 25;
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

    public IReadOnlyList<Sample> Best(BaselineKey key, double arcsecPerPixel) {
        lock (gate) {
            Load();
            if (!best.TryGetValue(KeyOf(key), out var list)) return Array.Empty<Sample>();
            return list.Where(s => SameScale(s.ArcsecPerPixel, arcsecPerPixel)).ToArray();
        }
    }

    public void Record(BaselineKey key, DateTime timeUtc, double weight, double arcsecPerPixel) {
        if (!(weight > 0) || !double.IsFinite(weight)) return;
        lock (gate) {
            Load();
            string name = KeyOf(key);
            if (!best.TryGetValue(name, out var list)) best[name] = list = new List<Sample>();
            long second = timeUtc.Ticks / TimeSpan.TicksPerSecond;
            list.RemoveAll(s => s.TimeUtc.Ticks / TimeSpan.TicksPerSecond == second);
            list.Add(new Sample(timeUtc, weight, arcsecPerPixel));
            list.Sort((a, b) => b.Weight.CompareTo(a.Weight));
            if (list.Count > Kept) list.RemoveRange(Kept, list.Count - Kept);
            Save();
        }
    }

    public void Forget() { lock (gate) { best = new(); Save(); } }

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
