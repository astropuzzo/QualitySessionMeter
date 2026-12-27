using System.Globalization;
using System.IO;
using System.Text;

/// <summary>Twenty small generated FITS frames: a clean start, two trailed frames, a passing cloud and stars that widen towards the end.</summary>
internal static class SampleNight {
    public static string Write(string folder) {
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        Directory.CreateDirectory(folder);
        var start = new DateTime(2026, 1, 10, 20, 0, 0, DateTimeKind.Utc);
        for (int i = 0; i < 20; i++) {
            double light = i is 11 or 12 ? .35 : 1, wide = 1.4 + Math.Max(0, i - 14) * .28, stretch = i is 6 or 7 ? 2.1 : 1;
            File.WriteAllBytes(Path.Combine(folder, $"M 31_L_300s_{i:0000}.fits"), Frame(i, start.AddMinutes(i * 6), light, wide, stretch, 65 - i));
        }
        return folder;
    }

    private static byte[] Frame(int index, DateTime time, double light, double sigma, double stretch, double altitude) {
        const int w = 1200, h = 900;
        var pixels = new double[w * h]; var random = new Random(100 + index); var places = new Random(7);
        for (int i = 0; i < pixels.Length; i++) pixels[i] = 1000 + 14 * (random.NextDouble() + random.NextDouble() + random.NextDouble() - 1.5);
        for (int n = 0; n < 700; n++) {
            double x = 20 + places.NextDouble() * (w - 40), y = 20 + places.NextDouble() * (h - 40), peak = (600 + 9000 * Math.Pow(places.NextDouble(), 3)) * light / (sigma * sigma / 1.96);
            for (int dy = -12; dy <= 12; dy++) for (int dx = -12; dx <= 12; dx++) {
                int px = (int)x + dx, py = (int)y + dy; if (px < 0 || py < 0 || px >= w || py >= h) continue;
                double ex = (px - x) / (sigma * stretch), ey = (py - y) / sigma; pixels[py * w + px] += peak * Math.Exp(-.5 * (ex * ex + ey * ey));
            }
        }
        string C(string key, object value) => $"{key,-8}= {(value is string s ? $"'{s}'" : Convert.ToString(value, CultureInfo.InvariantCulture)),20}".PadRight(80);
        var header = new StringBuilder().Append("SIMPLE  =                    T".PadRight(80)).Append(C("BITPIX", 16)).Append(C("NAXIS", 2)).Append(C("NAXIS1", w)).Append(C("NAXIS2", h)).Append(C("BZERO", 32768))
            .Append(C("IMAGETYP", "LIGHT")).Append(C("OBJECT", "M 31")).Append(C("FILTER", "L")).Append(C("EXPTIME", 300)).Append(C("GAIN", 100)).Append(C("XPIXSZ", 3.76)).Append(C("FOCALLEN", 800))
            .Append(C("CENTALT", altitude)).Append(C("PIERSIDE", "East")).Append(C("DATE-OBS", time.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture))).Append("END".PadRight(80));
        while (header.Length % 2880 != 0) header.Append(' ');
        var bytes = new byte[header.Length + (w * h * 2 + 2879) / 2880 * 2880];
        Encoding.ASCII.GetBytes(header.ToString()).CopyTo(bytes, 0);
        for (int i = 0; i < pixels.Length; i++) { short v = (short)((int)Math.Clamp(pixels[i], 0, 65535) - 32768); bytes[header.Length + 2 * i] = (byte)(v >> 8); bytes[header.Length + 2 * i + 1] = (byte)v; }
        return bytes;
    }
}
