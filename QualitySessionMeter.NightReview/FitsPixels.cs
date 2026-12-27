using NINA.Core.Enum;
using NINA.Image.ImageAnalysis;
using NINA.Image.ImageData;
using NINA.Plugin.QualitySessionMeter.Core;
using System.IO;
using System.Text;

/// <summary>16-bit FITS pixels, measured with N.I.N.A.'s own statistics and star detector.</summary>
sealed class FitsPixels : IReviewPixelSource {
    public async Task<ReviewPixels> LoadAsync(string path, bool bayer, bool measure, CancellationToken token) {
        var (pixels, width, height) = Read(path);
        if (!measure) return new ReviewPixels(pixels, width, height, -1, double.NaN);
        var data = new BaseImageData(pixels, width, height, 16, bayer, new ImageMetaData(), null, new StarDetection(), new StarAnnotator());
        double sky = (await data.Statistics).Median;
        var render = await data.RenderImage().Stretch(.2, -2.8, false);
        // The detector itself; the wrapper around it needs a N.I.N.A. profile.
        var found = await new StarDetection().Detect(render, render.Image.Format, new StarDetectionParams { Sensitivity = StarSensitivityEnum.Normal, NoiseReduction = NoiseReductionEnum.None }, null, token);
        return new ReviewPixels(pixels, width, height, found?.DetectedStars ?? -1, sky);
    }

    private static (ushort[] Pixels, int Width, int Height) Read(string path) {
        using var stream = File.OpenRead(path);
        var cards = new Dictionary<string, string>(); var block = new byte[2880]; bool done = false;
        while (!done) {
            stream.ReadExactly(block);
            for (int i = 0; i < 2880; i += 80) {
                string card = Encoding.ASCII.GetString(block, i, 80), key = card[..8].Trim();
                if (key == "END") { done = true; break; }
                if (card[8] == '=') cards[key] = card[10..].Split('/')[0].Trim();
            }
        }
        if (cards["BITPIX"] != "16") throw new NotSupportedException("Only 16-bit FITS files are supported here.");
        int width = int.Parse(cards["NAXIS1"]), height = int.Parse(cards["NAXIS2"]);
        int zero = cards.TryGetValue("BZERO", out var z) ? (int)double.Parse(z) : 0;
        var raw = new byte[width * height * 2]; stream.ReadExactly(raw);
        var pixels = new ushort[width * height];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = (ushort)((short)(raw[2 * i] << 8 | raw[2 * i + 1]) + zero);
        return (pixels, width, height);
    }
}
