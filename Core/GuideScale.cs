using System;

namespace NINA.Plugin.QualitySessionMeter.Core;

/// <summary>Turns the guiding limits, which are angles on the sky, into pixels of the user's own images.</summary>
public static class GuideScale {
    public const string MissingSetup = "Enter the focal length of the telescope and the pixel size of the camera in N.I.N.A. under Options > Equipment, and this page shows the guiding limits in pixels of your images.";

    public static double ArcsecPerPixel(double focalLengthMm, double pixelSizeMicrons) =>
        focalLengthMm > 0 && pixelSizeMicrons > 0 && double.IsFinite(focalLengthMm) && double.IsFinite(pixelSizeMicrons)
            ? 206.264806 * pixelSizeMicrons / focalLengthMm : double.NaN;

    public static string Limits(double focalLengthMm, double pixelSizeMicrons, double rms, double excursion, double jump) {
        double scale = ArcsecPerPixel(focalLengthMm, pixelSizeMicrons);
        if (double.IsNaN(scale)) return MissingSetup;
        return $"With your telescope ({focalLengthMm:0} mm) and camera ({pixelSizeMicrons:0.##} µm pixels) one pixel of your images covers {scale:0.00} arcseconds of sky at bin 1×1. "
            + $"Your limits in pixels: guide RMS {rms:0.##}″ is about {rms / scale:0.0} px, an excursion counts from {excursion:0.##}″, about {excursion / scale:0.0} px, "
            + $"and a large jump from {jump:0.##}″, about {jump / scale:0.0} px. At bin 2×2 each pixel covers twice the angle.";
    }

    public static string Caps(double focalLengthMm, double pixelSizeMicrons, double rms, double excursion, double jump) {
        double scale = ArcsecPerPixel(focalLengthMm, pixelSizeMicrons);
        return double.IsNaN(scale) ? ""
            : $"In pixels of your images at bin 1×1: guide RMS about {rms / scale:0.0} px, long excursion about {excursion / scale:0.0} px, large jump about {jump / scale:0.0} px.";
    }
}
