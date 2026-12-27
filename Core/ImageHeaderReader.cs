using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;

namespace NINA.Plugin.QualitySessionMeter.Core;

/// <summary>What a saved frame says about itself: the acquisition context a review needs.</summary>
public sealed record ReviewHeader {
    public string ImageType { get; init; } = "";
    public string Target { get; init; } = "";
    public string Filter { get; init; } = "";
    public string Camera { get; init; } = "";
    public string PierSide { get; init; } = "Unknown";
    public string BayerPattern { get; init; } = "";
    public double ExposureSeconds { get; init; } = double.NaN;
    public double AltitudeDegrees { get; init; } = double.NaN;
    public double FocalLength { get; init; } = double.NaN;
    public double PixelSize { get; init; } = double.NaN;
    public int Gain { get; init; } = -1;
    public int Offset { get; init; } = -1;
    public int BinX { get; init; } = 1;
    public int BinY { get; init; } = 1;
    public DateTime ExposureStartUtc { get; init; }

    // A file without an image type is assumed to be a light frame: older captures omit the keyword.
    public bool IsLight => string.IsNullOrWhiteSpace(ImageType) || ImageType.StartsWith("LIGHT", StringComparison.OrdinalIgnoreCase);
    public bool Bayer => BayerPattern.ToUpperInvariant() is "RGGB" or "BGGR" or "GRBG" or "GBRG";
    public double RaDegrees { get; init; } = double.NaN;
    public double DecDegrees { get; init; } = double.NaN;
    // N.I.N.A. writes XPIXSZ as the binned pixel, so binning is already in it.
    public double ArcsecPerPixel => FocalLength > 0 && PixelSize > 0 ? 206.264806 * PixelSize / FocalLength : double.NaN;
}

/// <summary>Reads the FITS keywords of a FITS or XISF file without loading its pixels.</summary>
public static class ImageHeaderReader {
    public static readonly string[] Extensions = { ".fits", ".fit", ".fts", ".xisf" };

    public static ReviewHeader Read(string path) {
        var cards = Path.GetExtension(path).Equals(".xisf", StringComparison.OrdinalIgnoreCase) ? ReadXisf(path) : ReadFits(path);
        string Text(params string[] keys) { foreach (var key in keys) if (cards.TryGetValue(key, out var value) && value.Length > 0) return value; return ""; }
        double Number(params string[] keys) => double.TryParse(Text(keys), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : double.NaN;
        int Whole(int fallback, params string[] keys) { double value = Number(keys); return double.IsFinite(value) ? (int)Math.Round(value) : fallback; }
        DateTime.TryParse(Text("DATE-OBS"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var start);
        string side = Text("PIERSIDE");
        return new ReviewHeader {
            ImageType = Text("IMAGETYP"), Target = Text("OBJECT"), Filter = Text("FILTER"), Camera = Text("INSTRUME"),
            PierSide = side.Length > 0 ? side : "Unknown", BayerPattern = Text("BAYERPAT"),
            ExposureSeconds = Number("EXPOSURE", "EXPTIME"), AltitudeDegrees = Number("CENTALT", "OBJCTALT"),
            RaDegrees = Number("RA"), DecDegrees = Number("DEC"), FocalLength = Number("FOCALLEN"), PixelSize = Number("XPIXSZ"),
            Gain = Whole(-1, "GAIN"), Offset = Whole(-1, "OFFSET"), BinX = Math.Max(1, Whole(1, "XBINNING")), BinY = Math.Max(1, Whole(1, "YBINNING")),
            ExposureStartUtc = start
        };
    }

    private static Dictionary<string, string> ReadFits(string path) {
        var cards = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var stream = File.OpenRead(path);
        var block = new byte[2880];
        // A header longer than 100 blocks is not a camera frame.
        for (int n = 0; n < 100; n++) {
            if (stream.Read(block, 0, block.Length) < block.Length) break;
            for (int i = 0; i < block.Length; i += 80) {
                string card = Encoding.ASCII.GetString(block, i, 80);
                string key = card[..8].Trim();
                if (key == "END") return cards;
                if (card[8] == '=') cards[key] = Value(card[10..]);
            }
        }
        return cards;
    }

    // A FITS value is a quoted string (a doubled quote stands for one) or a bare token before the comment slash.
    private static string Value(string field) {
        string text = field.TrimStart();
        if (!text.StartsWith('\'')) { int slash = text.IndexOf('/'); return (slash >= 0 ? text[..slash] : text).Trim(); }
        var value = new StringBuilder();
        for (int i = 1; i < text.Length; i++) {
            if (text[i] != '\'') { value.Append(text[i]); continue; }
            if (i + 1 < text.Length && text[i + 1] == '\'') { value.Append('\''); i++; continue; }
            break;
        }
        return value.ToString().Trim();
    }

    private static Dictionary<string, string> ReadXisf(string path) {
        var cards = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var stream = File.OpenRead(path);
        var preamble = new byte[16];
        if (stream.Read(preamble, 0, 16) < 16 || Encoding.ASCII.GetString(preamble, 0, 8) != "XISF0100") return cards;
        int length = BitConverter.ToInt32(preamble, 8);
        if (length <= 0 || length > 64 * 1024 * 1024) return cards;
        var xml = new byte[length];
        if (stream.Read(xml, 0, length) < length) return cards;
        using var reader = XmlReader.Create(new MemoryStream(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        while (reader.Read()) {
            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "FITSKeyword") continue;
            string name = reader.GetAttribute("name"), value = reader.GetAttribute("value") ?? "";
            if (!string.IsNullOrWhiteSpace(name)) cards[name.Trim()] = value.Trim().Trim('\'').Trim();
        }
        return cards;
    }
}
