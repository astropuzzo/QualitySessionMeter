using NINA.Plugin.QualitySessionMeter.Core;
using NINA.Plugin.QualitySessionMeter.Models;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

internal static class ReportRegressionCheck {
    public static async Task Run(Action<bool,string> check) {
        string folder = Path.Combine(Path.GetTempPath(), "qsm-report-check-" + Guid.NewGuid().ToString("N"));
        var culture = CultureInfo.CurrentCulture;
        try {
            var frames = Enumerable.Range(1, 6).Select(i => new FrameQualityResult {
                FrameIndex = i, OriginalPath = $"frame_{i:000}.fits", FinalPath = $"frame_{i:000}.fits", Status = i == 4 ? FrameStatus.Warning : FrameStatus.Accepted,
                OverallQuality = 90.5 - i * 3.3, ConfidenceScore = 80.25, GuideRmsArcsec = .41 + i * .07, GuideSamples = 100,
                StarDeviationPercent = -1.5 * i, BackgroundDeviationPercent = 2.25 * i,
                ImageEvidence = new ImageEvidence { Attempted = true, Available = true, FwhmPixels = 3.2, StarSizeReference = 3, StarSizeRatio = 1.07,
                    HaloMeasured = true, HaloRatio = 1.3 }
            }).ToArray();
            // A decimal comma in a point list turns one point into two, so the plot must not follow the system language.
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("it-IT");
            string path = Path.Combine(folder, "report.html");
            await HtmlReportWriter.WriteAsync(path, frames, new List<SessionEvent>(), new DateTime(2026, 12, 4, 0, 0, 0, DateTimeKind.Utc));
            string html = File.ReadAllText(path);
            var plots = Regex.Matches(html, "<polyline points='([^']*)'").Select(m => m.Groups[1].Value).ToArray();
            check(plots.Length == 5 && plots.All(p => p.Split(' ').Length == 6 && p.Split(' ').All(point => Regex.IsMatch(point, @"^\d+(\.\d+)?,\d+(\.\d+)?$"))),
                "the report timeline is drawn the same on a system that writes decimals with a comma");
            check(html.Contains("<th>Star width</th><th>Halo</th>") && System.Net.WebUtility.HtmlDecode(html).Contains("<td>1.07 × sharpest</td><td>1.3 × normal</td>"),
                "the report lists star width and halo for each frame");
            check(Regex.Matches(html, "<h[1-6]").Select(m => m.Value).Distinct().SequenceEqual(new[] { "<h1", "<h2" }) && html.Contains(">To review</div><div class='big '>1<"),
                "the report counts frames to review on their own and keeps its headings in order");
        } finally {
            CultureInfo.CurrentCulture = culture;
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }
}
