using NINA.Plugin.QualitySessionMeter.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;

namespace NINA.Plugin.QualitySessionMeter.Core;

public static class HtmlReportWriter {
    public static async Task WriteAsync(
        string path,
        IReadOnlyList<FrameQualityResult> frames,
        IReadOnlyList<SessionEvent> events,
        DateTime createdUtc) {

        frames ??= Array.Empty<FrameQualityResult>();
        events ??= Array.Empty<SessionEvent>();

        int Count(FrameStatus status) => frames.Count(x => x.Status == status);
        int accepted = Count(FrameStatus.Accepted), review = Count(FrameStatus.Warning), rejected = Count(FrameStatus.Rejected);
        int judged = accepted + review + rejected;
        double hours = frames.Where(x => x.IsUsable).Sum(x => Math.Max(0, x.ExposureSeconds)) / 3600;

        var sb = new StringBuilder(64 * 1024);
        sb.AppendLine("<!doctype html><html lang='en'><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'>");
        sb.AppendLine("<title>QualitySessionMeter session report</title>");
        sb.AppendLine("<style>" + Style + "</style></head><body><main>");
        sb.Append("<header><h1>QualitySessionMeter</h1><p class='soft'>").Append(H(When(frames, createdUtc))).Append(", checked by QSM ").Append(H(ExposureAssessment.Version)).AppendLine("</p></header>");

        sb.AppendLine("<section><h2>Session</h2>");
        sb.Append("<p>").Append(Frames(frames.Count));
        if (judged > 0) sb.Append(FormattableString.Invariant($", {(accepted + review) * 100.0 / judged:0}% of the judged ones kept, {hours:0.0} h of good exposure"));
        sb.AppendLine(".</p><div class='counts'>");
        Tally(sb, "Accepted", accepted, "accepted", true);
        Tally(sb, "Warning", review, "to review", true);
        Tally(sb, "Rejected", rejected, "rejected", true);
        Tally(sb, "Learning", Count(FrameStatus.Learning), "provisional", false);
        Tally(sb, "Error", Count(FrameStatus.Error), "not assessed", false);
        sb.AppendLine("</div>" + Strip(frames));
        sb.AppendLine("<p class='soft'>One bar per frame, as tall as its quality. Letters: " + H(RejectionVisual.Legend) + ", ? to review.</p></section>");

        sb.AppendLine("<div class='two'><section><h2>What went wrong</h2>");
        Findings(sb, frames);
        sb.AppendLine("</section><section><h2>Problems that lasted</h2>");
        if (events.Count == 0) sb.AppendLine("<p class='soft'>None.</p>");
        else {
            sb.AppendLine("<table><thead><tr><th>Time</th><th>What</th><th>Frames</th></tr></thead><tbody>");
            foreach (var e in events) sb.Append("<tr><td>").Append(H(e.TimeRangeText)).Append("</td><td>").Append(H(e.PrimaryCause)).Append("</td><td>").Append(H(e.FramesText)).AppendLine("</td></tr>");
            sb.AppendLine("</tbody></table>");
        }
        sb.AppendLine("</section></div>");

        sb.AppendLine("<section><h2>Guiding, stars and sky</h2><div class='scroll'>" + Chart(frames) + "</div></section>");

        sb.AppendLine("<section><h2>Frames</h2><div class='tools'><label>Show <select id='verdict'><option value=''>all frames</option><option value='REJECTED'>rejected</option><option value='WARNING'>to review</option><option value='ACCEPTED'>accepted</option></select></label>"
            + "<label>Order <select id='order'><option value='frame'>by frame</option><option value='quality'>worst quality first</option></select></label><label>Find <input id='find' type='search' placeholder='file name or reason'></label></div>");
        sb.AppendLine("<div class='scroll'><table id='frames'><thead><tr><th>#</th><th>Verdict</th><th>Why</th><th>Quality</th><th>Guide RMS</th><th>Stars</th><th>Sky</th><th>Star width</th><th>Halo</th><th>Signal weight</th><th>File</th></tr></thead>");
        foreach (var f in frames) {
            string why = f.Status == FrameStatus.Accepted ? "" : f.WhyText.Length > 0 ? f.WhyText : f.ReasonText;
            sb.Append("<tbody data-frame='").Append(f.FrameIndex).Append("' data-quality='").Append(N(f.OverallQuality)).Append("' data-status='").Append(f.Status.ToString().ToUpperInvariant())
              .Append("' data-search='").Append(A($"{f.FileName} {f.StatusLabel} {why} {f.ReasonText}".ToLowerInvariant())).Append("'><tr>");
            Cell(sb, f.FrameIndex.ToString(CultureInfo.InvariantCulture));
            sb.Append("<td class='state'><i class='").Append(f.Status).Append("'></i>").Append(H(f.StatusLabel)).Append("</td><td class='why'>").Append(H(why)).Append("</td>");
            foreach (string value in new[] { f.QualityText, f.GuideRmsText, f.StarDeltaText, f.BackgroundDeltaText, f.StarWidthRatioText, f.HaloText, f.SignalWeightText, f.FileName }) Cell(sb, value);
            sb.Append("</tr><tr class='more'><td></td><td colspan='10'><details><summary>Measurements of frame ").Append(f.FrameIndex).Append("</summary>").Append(Measurements(f)).AppendLine("</details></td></tr></tbody>");
        }
        sb.AppendLine("</table></div></section>");
        sb.AppendLine("<script>" + Script + "</script></main></body></html>");

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(path, sb.ToString(), new UTF8Encoding(false));
    }

    private const string Style = ":root{color-scheme:dark;--bg:#14181c;--card:#1c2227;--line:#3d474f;--text:#eceff1;--soft:#b6c0c7;--ok:#2e9e5b;--review:#b7791f;--bad:#e05252;--none:#7d858c}"
        + "@media print{:root{color-scheme:light;--bg:#fff;--card:#fff;--line:#bbb;--text:#111;--soft:#444}.tools{display:none}}"
        + "*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--text);font:14px/1.45 'Segoe UI',system-ui,sans-serif}main{max-width:1440px;margin:auto;padding:20px;display:grid;gap:14px}"
        + "header{display:flex;flex-wrap:wrap;align-items:baseline;gap:4px 16px}h1{font-size:20px;margin:0}h2{font-size:15px;margin:0 0 8px}p{margin:0}.soft{color:var(--soft)}"
        + "section{background:var(--card);border:1px solid var(--line);border-radius:6px;padding:16px;min-width:0}.two{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(420px,100%),1fr));gap:14px}"
        + ".counts,.tools{display:flex;flex-wrap:wrap;gap:6px 20px;margin:8px 0}.tools{gap:12px 20px;margin-bottom:12px}i{display:inline-block;width:11px;height:11px;border-radius:2px;background:var(--none);margin-right:7px}"
        + "i.Accepted,i.Passed{background:var(--ok)}i.Warning,i.Review{background:var(--review)}i.Rejected{background:var(--bad)}"
        + "table{border-collapse:collapse;width:100%}th,td{text-align:left;padding:6px 12px 6px 0;vertical-align:top}th{font-weight:600;border-bottom:1px solid var(--line)}#frames tbody{border-bottom:1px solid var(--line)}#frames td{white-space:nowrap}#frames td.why{white-space:normal;min-width:260px}"
        + "#frames .more td{padding-top:0;white-space:normal}summary{cursor:pointer;color:var(--soft)}:focus-visible{outline:3px solid var(--text);outline-offset:2px}select,input{font:inherit;color:var(--text);background:var(--bg);border:1px solid var(--none);border-radius:4px;padding:6px 8px}"
        + ".scroll{overflow-x:auto}svg{display:block;width:100%;height:auto}svg text{fill:var(--text);font-size:12px}.checks{display:grid;grid-template-columns:repeat(auto-fit,minmax(180px,1fr));gap:0 18px;margin:8px 0;max-width:1100px}.checks div{border-top:1px solid var(--line);padding:6px 0}"
        + ".proof{width:min(405px,100%);image-rendering:pixelated;display:block;margin:8px 0}.regions{width:auto}";

    private const string Script = "const body=document.getElementById('frames'),rows=[...body.tBodies],get=id=>document.getElementById(id);function show(){const v=get('verdict').value,q=get('find').value.toLowerCase();"
        + "const quality=r=>r.dataset.quality===''?999:Number(r.dataset.quality);rows.sort((a,b)=>get('order').value==='quality'?quality(a)-quality(b):a.dataset.frame-b.dataset.frame).forEach(r=>{r.hidden=!!(v&&r.dataset.status!==v)||!!(q&&!r.dataset.search.includes(q));body.append(r)})}"
        + "['verdict','order'].forEach(id=>get(id).addEventListener('change',show));get('find').addEventListener('input',show);";

    private static string When(IReadOnlyList<FrameQualityResult> frames, DateTime createdUtc) {
        var times = frames.Select(f => f.TimestampUtc).Where(t => t != default).OrderBy(t => t).ToArray();
        string Local(DateTime utc, string format) => utc.ToLocalTime().ToString(format, CultureInfo.InvariantCulture);
        return times.Length == 0 ? "Session of " + Local(createdUtc == default ? DateTime.UtcNow : createdUtc, "yyyy-MM-dd")
            : $"Session of {Local(times[0], "yyyy-MM-dd")}, frames from {Local(times[0], "HH:mm")} to {Local(times[^1], "HH:mm")}";
    }

    private static string Frames(int count) => count == 1 ? "1 frame" : count.ToString(CultureInfo.InvariantCulture) + " frames";

    private static void Tally(StringBuilder sb, string cls, int count, string label, bool always) {
        if (always || count > 0) sb.Append("<span><i class='").Append(cls).Append("'></i>").Append(count).Append(' ').Append(label).Append("</span>");
    }

    private static void Cell(StringBuilder sb, string value) => sb.Append("<td>").Append(H(value)).Append("</td>");

    private static string Measurements(FrameQualityResult frame) {
        var sb = new StringBuilder("<div class='checks'>");
        foreach (var check in frame.Checks) {
            sb.Append("<div><b>").Append(H(check.Name)).Append("</b><br><i class='").Append(check.State).Append("'></i>").Append(H(check.StateText)).Append("<br>").Append(H(check.Value))
              .Append("<br><span class='soft'>").Append(H(check.Note)).Append("</span></div>");
        }
        return sb.Append("</div>").Append(StarProof(frame)).ToString();
    }

    private static string StarProof(FrameQualityResult frame) {
        var image = frame.ImageEvidence;
        var sb = new StringBuilder();
        Picture(sb, image.PreviewPngBase64, 50000, "The typical star of this frame, and six of them.");
        Picture(sb, image.ExtendedPreviewPngBase64, 100000, "The same stars with their surroundings.");
        if (image.Regions.Length > 0) {
            sb.Append("<table class='regions'><thead><tr><th>Part of the image</th><th>Star light</th><th>Elongation</th><th>Stars compared</th><th>Sky</th><th>Noise</th></tr></thead><tbody>");
            foreach (var region in image.Regions.OrderBy(r => r.RegionId)) {
                sb.Append("<tr>");
                Cell(sb, region.RegionId == 0 ? "Center" : "Corner " + region.RegionId);
                Cell(sb, region.PhotometryAvailable ? Text(region.RelativeFlux * 100, "0") + "%" : "N/A");
                Cell(sb, Text(region.Eccentricity, "0.00"));
                Cell(sb, region.ExpectedReferenceStars > 0 ? region.MatchedStars + " of " + region.ExpectedReferenceStars : "N/A");
                Cell(sb, Text(region.Background, "0"));
                Cell(sb, Text(region.Noise, "0.0"));
                sb.Append("</tr>");
            }
            sb.Append("</tbody></table>");
        }
        return sb.ToString();
    }

    private static void Picture(StringBuilder sb, string png, int limit, string caption) {
        if (string.IsNullOrEmpty(png) || png.Length > limit || !System.Text.RegularExpressions.Regex.IsMatch(png, @"^[A-Za-z0-9+/=]+$")) return;
        sb.Append("<img class='proof' loading='lazy' alt='").Append(A(caption)).Append("' src='data:image/png;base64,").Append(png).Append("'><p class='soft'>").Append(H(caption)).Append("</p>");
    }

    private static string Strip(IReadOnlyList<FrameQualityResult> frames) {
        const double width = 1320, ground = 112;
        double step = width / Math.Max(frames.Count, 24), lastText = -40;
        var sb = new StringBuilder("<svg viewBox='0 0 1320 130' role='img' aria-label='One bar per frame, as tall as its quality'><line x1='0' x2='1320' y1='112' y2='112' stroke='var(--line)'/>");
        for (int i = 0; i < frames.Count; i++) {
            var f = frames[i];
            double tall = Finite(f.OverallQuality) && f.Status is not (FrameStatus.Learning or FrameStatus.Error) ? Math.Max(4, f.OverallQuality * .9) : 20, x = i * step;
            string color = f.Status switch { FrameStatus.Accepted => "ok", FrameStatus.Warning => "review", FrameStatus.Rejected => "bad", _ => "none" };
            sb.Append(FormattableString.Invariant($"<rect x='{x + step * .08:0.##}' y='{ground - tall:0.##}' width='{step * .84:0.##}' height='{tall:0.##}' fill='var(--{color})'><title>")).Append(H(RejectionVisual.GetTooltip(f))).Append("</title></rect>");
            string letters = f.Status == FrameStatus.Warning ? "?" : f.Status is FrameStatus.Rejected or FrameStatus.Error ? RejectionVisual.GetIcons(f) : "";
            if (letters.Length > 0 && x - lastText >= 9 * letters.Length) {
                sb.Append(FormattableString.Invariant($"<text x='{x + step / 2:0.##}' y='12' text-anchor='middle'>")).Append(H(letters)).Append("</text>");
                lastText = x;
            }
            if (i == 0 || (i == frames.Count - 1 && x > 40)) sb.Append(FormattableString.Invariant($"<text x='{x + step / 2:0.##}' y='127' text-anchor='{(i == 0 ? "start" : "end")}'>{f.FrameIndex}</text>"));
        }
        return sb.Append("</svg>").ToString();
    }

    private static string Chart(IReadOnlyList<FrameQualityResult> frames) {
        const int left = 0, width = 1320, band = 110;
        double guideMax = Math.Max(2.0, frames.Where(x => Finite(x.GuideRmsArcsec)).Select(x => x.GuideRmsArcsec).DefaultIfEmpty(2).Max() * 1.1);
        var sb = new StringBuilder("<svg viewBox='0 0 1320 286' style='min-width:720px' role='img' aria-label='Guide RMS, star count and sky level of every frame'>");
        Band(sb, 20, band, FormattableString.Invariant($"Guide RMS, 0 to {guideMax:0.0} arcseconds"));
        Band(sb, 170, band, "Stars (yellow) and sky (red) against the last good frames, from -50% to +50%");
        Line(sb, frames, left, 20, width, band, x => x.GuideRmsArcsec, 0, guideMax, "#81c995", false);
        Line(sb, frames, left, 170, width, band, x => x.StarDeviationPercent, -50, 50, "#d9a514", false);
        Line(sb, frames, left, 170, width, band, x => x.BackgroundDeviationPercent, -50, 50, "#e07a70", false);
        return sb.Append("</svg>").ToString();
    }

    private static void Band(StringBuilder sb, int top, int height, string title) =>
        sb.Append($"<text x='0' y='{top - 6}'>{H(title)}</text><rect x='0' y='{top}' width='1320' height='{height}' fill='none' stroke='var(--line)'/><line x1='0' y1='{top + height / 2}' x2='1320' y2='{top + height / 2}' stroke='var(--line)' stroke-dasharray='4 5'/>");

    private static void Line(StringBuilder sb, IReadOnlyList<FrameQualityResult> frames, double left, double top, double width, double height, Func<FrameQualityResult,double> selector, double min, double max, string color, bool dash) {
        var segment = new List<string>();
        void Flush() { if (segment.Count > 0) { sb.Append($"<polyline points='{string.Join(" ", segment)}' fill='none' stroke='{color}' stroke-width='2' {(dash ? "stroke-dasharray='5 4'" : "")}/>"); segment.Clear(); } }
        for (int i = 0; i < frames.Count; i++) {
            double v = selector(frames[i]);
            if (!Finite(v)) { Flush(); continue; }
            v = Math.Clamp(v, min, max);
            double x = frames.Count == 1 ? left + width / 2 : left + i * width / (frames.Count - 1.0);
            double y = top + height * (1 - (v - min) / Math.Max(0.000001, max - min));
            segment.Add(FormattableString.Invariant($"{x:0.##},{y:0.##}"));
        }
        Flush();
    }

    private static void Findings(StringBuilder sb, IReadOnlyList<FrameQualityResult> frames) {
        // One frame can fail several checks; each is counted once per frame.
        var rows = frames.SelectMany(f => f.RejectReasons.Select(r => (Check: FrameChecks.CheckOf(r), Rejected: true, f.FrameIndex))
                .Concat(f.Status == FrameStatus.Warning ? f.ReviewReasons.Select(r => (Check: FrameChecks.CheckOf(r), Rejected: false, f.FrameIndex)) : Array.Empty<(string, bool, int)>()))
            .Distinct().GroupBy(x => x.Check).Select(g => (Check: g.Key, Rejected: g.Count(x => x.Rejected), Review: g.Count(x => !x.Rejected))).OrderByDescending(x => x.Rejected).ThenByDescending(x => x.Review).ToArray();
        if (rows.Length == 0) { sb.AppendLine("<p class='soft'>Nothing.</p>"); return; }
        sb.AppendLine("<table><thead><tr><th>Check</th><th>Rejected</th><th>To review</th></tr></thead><tbody>");
        foreach (var row in rows) sb.Append("<tr><td>").Append(H(row.Check)).Append("</td><td>").Append(row.Rejected).Append("</td><td>").Append(row.Review).AppendLine("</td></tr>");
        sb.AppendLine("</tbody></table>");
    }

    private static string Text(double value, string format) => Finite(value) ? value.ToString(format, CultureInfo.InvariantCulture) : "N/A";
    private static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
    private static string N(double v) => Finite(v) ? v.ToString("0.####", CultureInfo.InvariantCulture) : "";
    private static string H(string v) => WebUtility.HtmlEncode(v ?? "");
    private static string A(string v) => H(v).Replace("'", "&#39;");
}
