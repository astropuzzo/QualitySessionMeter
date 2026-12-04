using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace NINA.Plugin.QualitySessionMeter.Core;

/// <summary>One row of an earlier frames.csv: the verdict then, and the inputs that are not in the image file.</summary>
public sealed record PreviousFrame {
    public string Status { get; init; } = "";
    public string RejectReasons { get; init; } = "";
    public string Version { get; init; } = "";
    public int Stars { get; init; } = -1;
    public double Background { get; init; } = double.NaN;
    public int GuideSamples { get; init; }
    public double GuideRms { get; init; } = double.NaN;
    public double GuidePeak { get; init; } = double.NaN;
    public double GuideSustainedSeconds { get; init; } = double.NaN;
    public int ReadoutModeIndex { get; init; } = -1;
    public bool HasGuideData => GuideSamples > 0 && double.IsFinite(GuideRms) && double.IsFinite(GuidePeak);
}

/// <summary>Finds and reads the reports QSM wrote when the frames were taken.</summary>
public static class PreviousSessionReport {
    private const string ReviewFolder = "Reviews";

    /// <summary>Frames are matched by file name, whatever folder they sit in now and whether they carry the BAD_ prefix.</summary>
    public static string Key(string path) {
        string name = Path.GetFileName(path ?? "");
        // A report from another computer keeps that computer's separators.
        int slash = Math.Max(name.LastIndexOf('\\'), name.LastIndexOf('/'));
        if (slash >= 0) name = name[(slash + 1)..];
        return (name.StartsWith("BAD_", StringComparison.OrdinalIgnoreCase) ? name[4..] : name).ToLowerInvariant();
    }

    /// <summary>Reports beside the images or up to three folders above them, oldest first. Earlier reviews are not reports.</summary>
    public static IReadOnlyList<string> Find(string imageFolder) {
        var found = new List<string>();
        var folder = new DirectoryInfo(imageFolder);
        for (int level = 0; level < 4 && folder != null; level++, folder = folder.Parent) {
            foreach (string name in new[] { SessionPathResolver.FolderName, "QSM" }) {
                string root = Path.Combine(folder.FullName, name);
                if (!Directory.Exists(root)) continue;
                found.AddRange(Directory.EnumerateFiles(root, "frames.csv", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
                    .Where(p => !p.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Contains(ReviewFolder, StringComparer.OrdinalIgnoreCase)));
            }
        }
        return found.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(File.GetLastWriteTimeUtc).ToArray();
    }

    /// <summary>All rows of the given reports by frame key. A later report replaces an earlier one for the same frame.</summary>
    public static Dictionary<string, PreviousFrame> Load(IEnumerable<string> reports) {
        var frames = new Dictionary<string, PreviousFrame>(StringComparer.Ordinal);
        foreach (string report in reports ?? Array.Empty<string>()) {
            List<string[]> rows;
            try { rows = Parse(File.ReadAllText(report, Encoding.UTF8)); } catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; }
            if (rows.Count < 2) continue;
            var column = rows[0].Select((name, index) => (name: name.Trim().TrimStart('﻿'), index)).ToDictionary(c => c.name, c => c.index, StringComparer.OrdinalIgnoreCase);
            if (!column.ContainsKey("Filename") || !column.ContainsKey("Status")) continue;
            foreach (var row in rows.Skip(1)) {
                string Text(string name) => column.TryGetValue(name, out int i) && i < row.Length ? row[i] : "";
                double Number(string name) => double.TryParse(Text(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.NaN;
                int Whole(string name, int fallback) { double v = Number(name); return double.IsFinite(v) ? (int)Math.Round(v) : fallback; }
                string key = Key(Text("Filename"));
                if (key.Length == 0) continue;
                frames[key] = new PreviousFrame {
                    Status = Text("Status"), RejectReasons = Text("RejectReasons"), Version = Text("AssessmentVersion"),
                    Stars = Whole("Stars", -1), Background = Number("Background"), GuideSamples = Whole("GuideSamples", 0),
                    GuideRms = Number("GuideRMS"), GuidePeak = Number("MaxGuideExcursion"), GuideSustainedSeconds = Number("SustainedExcursionSeconds"),
                    ReadoutModeIndex = Whole("ReadoutModeIndex", -1)
                };
            }
        }
        return frames;
    }

    // Quoted fields may hold commas, doubled quotes and line breaks.
    private static List<string[]> Parse(string text) {
        var rows = new List<string[]>(); var row = new List<string>(); var field = new StringBuilder(); bool quoted = false;
        for (int i = 0; i < text.Length; i++) {
            char c = text[i];
            if (quoted) {
                if (c != '"') field.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else quoted = false;
            } else if (c == '"') quoted = true;
            else if (c == ',') { row.Add(field.ToString()); field.Clear(); }
            else if (c == '\n' || c == '\r') {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(field.ToString()); field.Clear();
                if (row.Count > 1 || row[0].Length > 0) rows.Add(row.ToArray());
                row.Clear();
            } else field.Append(c);
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add(row.ToArray()); }
        return rows;
    }
}
