using NINA.Image.Interfaces;
using NINA.Profile.Interfaces;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.QualitySessionMeter.Core;

/// <summary>Loads a saved frame through N.I.N.A. and, when asked, measures it the way a live frame is measured.</summary>
public sealed class NinaReviewPixelSource : IReviewPixelSource {
    private readonly IImageDataFactory factory;
    private readonly IProfileService profile;

    public NinaReviewPixelSource(IImageDataFactory factory, IProfileService profile) {
        this.factory = factory;
        this.profile = profile;
    }

    public async Task<ReviewPixels> LoadAsync(string path, bool bayer, bool measure, CancellationToken token) {
        var data = await Compatibility.HostApi.LoadImage(factory, path, bayer, token);
        int stars = -1; double sky = double.NaN;
        if (measure) {
            sky = (await data.Statistics).Median;
            // Same stretch and detector settings as the live fallback, so counts are comparable with live sessions.
            var image = profile.ActiveProfile.ImageSettings;
            var render = await data.RenderImage().Stretch(image.AutoStretchFactor, image.BlackClipping, image.UnlinkedStretch);
            await render.DetectStars(false, image.StarSensitivity, image.NoiseReduction, token, default);
            stars = data.StarDetectionAnalysis?.DetectedStars ?? -1;
        }
        return new ReviewPixels(data.Data.FlatArray, data.Properties.Width, data.Properties.Height, stars, sky);
    }
}
