using Newtonsoft.Json;
using NINA.Plugin.QualitySessionMeter.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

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
    private Dictionary<string, List<Sample>> best = new();
    private DateTime loadedStamp;

    // The number changes when weights are measured differently, so old values are never compared with new ones.
    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NINA", "QualitySessionMeter", "SignalWeightHistory2.json");
    public static SignalWeightHistory Shared { get; } = new(DefaultPath);

    /// <param name="path">The file to keep the history in, or null to keep it in memory only.</param>
    public SignalWeightHistory(string path = null) => this.path = path;

    // Camera name, offset and readout mode differ between a live capture and a FITS header of the same frame.
    public static string KeyOf(BaselineKey key) => string.Join("|", (key.Target ?? "").Trim().ToUpperInvariant(), (key.Filter ?? "").Trim().ToUpperInvariant(),
        key.ExposureSeconds.ToString("R", CultureInfo.InvariantCulture), key.Gain, $"{key.BinX}x{key.BinY}", $"{key.ImageWidth}x{key.ImageHeight}");

    // Frames without a target name could be any field of the sky.
    private static bool Named(BaselineKey key) => !string.IsNullOrWhiteSpace(key.Target) && !key.Target.StartsWith(FieldNames.Prefix, StringComparison.Ordinal);

    /// <summary>
    /// The saved frames of the same target and scale from the nights within <paramref name="days"/> of <paramref name="timeUtc"/>.
    /// Of the same night only earlier frames count, as in a live session, so checking a night twice gives the same answer.
    /// </summary>
    public IReadOnlyList<Sample> Best(BaselineKey key, double arcsecPerPixel, DateTime timeUtc, double days) {
        if (!Named(key)) return Array.Empty<Sample>();
        lock (gate) {
            Refresh();
            if (!best.TryGetValue(KeyOf(key), out var list)) return Array.Empty<Sample>();
            var window = TimeSpan.FromDays(Math.Max(0, days));
            return list.Where(s => SameScale(s.ArcsecPerPixel, arcsecPerPixel) && (s.TimeUtc - timeUtc).Duration() <= window
                && (s.TimeUtc < timeUtc || s.TimeUtc - timeUtc > TimeSpan.FromHours(12))).ToArray();
        }
    }

    public int Targets { get { lock (gate) { Refresh(); return best.Count; } } }

    public void Record(BaselineKey key, DateTime timeUtc, double weight, double arcsecPerPixel) {
        if (!Named(key) || !(weight > 0) || !double.IsFinite(weight)) return;
        Update(() => {
            string name = KeyOf(key);
            if (!best.TryGetValue(name, out var list)) best[name] = list = new List<Sample>();
            long second = timeUtc.Ticks / TimeSpan.TicksPerSecond;
            list.RemoveAll(s => s.TimeUtc.Ticks / TimeSpan.TicksPerSecond == second);
            list.Add(new Sample(timeUtc, weight, arcsecPerPixel));
            var newest = list.Max(s => s.TimeUtc);
            best[name] = list.Where(s => newest - s.TimeUtc <= KeptFor)
                .GroupBy(s => Night(s.TimeUtc)).OrderByDescending(g => g.Key).Take(KeptNights)
                .SelectMany(g => g.OrderByDescending(s => s.Weight).Take(KeptPerNight))
                .OrderByDescending(s => s.Weight).ToList();
        });
    }

    public void Forget() => Update(() => best = new());

    // Groups frames by night for storage only: an evening and the morning after share a date once 12 hours are taken off UTC.
    private static DateTime Night(DateTime timeUtc) => timeUtc.AddHours(-12).Date;

    private static bool SameScale(double saved, double now) =>
        !(saved > 0) || !(now > 0) || Math.Abs(saved - now) <= ScaleTolerance * now;

    // Two N.I.N.A. windows may run side by side. Each change starts from what the other one saved last.
    private void Update(Action change) {
        lock (gate) {
            if (path == null) { change(); return; }
            using var mutex = new Mutex(false, "QualitySessionMeter.SignalWeightHistory");
            bool owned = false;
            try {
                try { owned = mutex.WaitOne(2000); } catch (AbandonedMutexException) { owned = true; }
                // Two saves can carry the same file time, so a change never trusts the time alone.
                bool readable = Refresh(always: true);
                change();
                // A file that could not be read is left alone, or this save would replace all the nights in it.
                if (owned && readable) Save();
            } finally { if (owned) mutex.ReleaseMutex(); }
        }
    }

    private bool Refresh(bool always = false) {
        if (path == null || !File.Exists(path)) return true;
        try {
            var stamp = File.GetLastWriteTimeUtc(path);
            if (!always && stamp == loadedStamp) return true;
            best = QsmJson.Deserialize<Dictionary<string, List<Sample>>>(File.ReadAllText(path)) ?? new();
            loadedStamp = stamp;
            return true;
        } catch (JsonException) {
            // Damaged content cannot be saved by waiting; it is replaced with the next frame.
            best = new();
            return true;
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private void Save() {
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            File.WriteAllText(temp, QsmJson.Serialize(best));
            File.Move(temp, path, true);
            loadedStamp = File.GetLastWriteTimeUtc(path);
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
