using System.IO;
using NINA.Plugin.QualitySessionMeter.Core;
using NINA.Plugin.QualitySessionMeter.Models;
using NINA.Plugin.QualitySessionMeter.Settings;
using NINA.Plugin.QualitySessionMeter.Testing;
using System.Globalization;

// NightReview <report-root> <history.json or -> <Tolerant|Balanced|Strict> <image-folder> [more folders, in date order]
if (args.Length < 4) { Console.WriteLine("NightReview <report-root> <history.json or -> <Tolerant|Balanced|Strict> <image-folder>..."); return 1; }
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var history = args[1] == "-" ? null : new SignalWeightHistory(args[1]);
var settings = new QualitySettings(new InMemoryPluginOptionsAccessor()) { Enabled = true, Mode = SettingsMode.Simple, Strictness = Enum.Parse<Strictness>(args[2]) };
foreach (string folder in args.Skip(3)) {
    var clock = System.Diagnostics.Stopwatch.StartNew();
    var result = await new SessionReviewer(history).RunAsync(folder, new FitsPixels(), settings, null, default, args[0]);
    Console.WriteLine($"== {folder} ({args[2]}, {clock.Elapsed.TotalSeconds:0} s)");
    foreach (string line in result.Summary()) Console.WriteLine(line);
    foreach (var frame in result.Frames.Select(f => f.Result)) {
        var i = frame.ImageEvidence;
        Console.WriteLine(string.Join(" ", $"{frame.FrameIndex,3} {frame.FileName[Math.Max(0, frame.FileName.Length - 9)..^5]} {frame.TimestampUtc:HH:mm} {frame.Status,-8}",
            $"q{frame.OverallQuality,3:0} stars {frame.StarCount,4} {frame.StarDeviationPercent,5:0}% sky {frame.BackgroundDeviationPercent,4:0}%",
            $"rms {frame.GuideRmsArcsec:0.00} ecc {i.Eccentricity:0.00} fwhm {i.FwhmPixels:0.0} {i.StarSizeRatio:0.00}x flux {i.RelativeFlux * 100,3:0}% weight {i.SignalWeightRatio * 100,3:0}% halo {i.HaloRatio:0.0}x",
            $"alt {frame.AltitudeDegrees:0} | {string.Join(",", frame.RejectReasons)} | {string.Join(",", frame.ReviewReasons)}"));
    }
}
return 0;
