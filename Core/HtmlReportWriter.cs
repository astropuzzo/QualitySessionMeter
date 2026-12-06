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

        var accepted = frames.Where(x => x.Status == FrameStatus.Accepted).ToArray();
        var usable = frames.Where(x => x.IsUsable).ToArray();
        int toReview = frames.Count(x => x.Status == FrameStatus.Warning);
        int provisional = frames.Count(x => x.Status == FrameStatus.Learning);
        var best = accepted.OrderByDescending(x => x.OverallQuality).ThenByDescending(x => x.ConfidenceScore).Take(8).ToArray();
        var worst = accepted.OrderBy(x => x.OverallQuality).ThenBy(x => x.ConfidenceScore).Take(8).ToArray();
        int rejected = frames.Count(x => x.Status == FrameStatus.Rejected);
        double acceptance = usable.Length + rejected == 0 ? 0 : usable.Length * 100.0 / (usable.Length + rejected);
        double meanQuality = usable.Select(x => x.OverallQuality).DefaultIfEmpty(0).Average();

        var sb = new StringBuilder(64 * 1024);
        sb.AppendLine("<!doctype html><html lang='en'><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'>");
        sb.AppendLine("<title>QualitySessionMeter session report</title>");
        sb.AppendLine("<style>");
        sb.AppendLine("*{box-sizing:border-box}body{margin:0;background:#0f1115;color:#f1f3f4;font:14px 'Segoe UI',Arial,sans-serif}main{max-width:1440px;margin:auto;padding:24px}h1{margin:0;font-size:28px}h2{font-size:17px;margin:0 0 12px}.label{font-size:12px;color:#9aa0a6;margin:0 0 7px}.note{font-size:12px;color:#9aa0a6}.muted{color:#9aa0a6}.top{display:flex;justify-content:space-between;align-items:flex-end;gap:20px;margin-bottom:18px}.grid{display:grid;grid-template-columns:repeat(7,minmax(110px,1fr));gap:10px}.card{background:#171a20;border:1px solid #2a3039;border-radius:10px;padding:14px}.section{margin-top:12px}.big{font-size:28px;font-weight:650}.good{color:#81c995}.bad{color:#f28b82}.accent{color:#8ab4f8}.two{display:grid;grid-template-columns:1fr 1fr;gap:10px}.legend{display:flex;gap:14px;flex-wrap:wrap;color:#bdc1c6;margin:0 0 8px}.dot{display:inline-block;width:9px;height:9px;border-radius:50%;margin-right:5px}.reject-key{display:inline-block;color:#ffd7d3;background:#542329;border:1px solid #f28b82;border-radius:5px;padding:3px 8px;margin-right:5px;font-size:12px}.rank{display:grid;grid-template-columns:50px 1fr 90px;gap:8px;padding:7px 0;border-top:1px solid #2a3039}.rank:first-of-type{border-top:0}.event{display:grid;grid-template-columns:55px 170px 1fr 78px 72px;gap:8px;padding:8px 0;border-bottom:1px solid #2a3039}.pill{border:1px solid #353b45;border-radius:999px;padding:3px 8px;font-size:12px}.tools{display:flex;gap:8px;flex-wrap:wrap;margin-bottom:9px}input,select,button{background:#11151b;color:#f1f3f4;border:1px solid #343b46;border-radius:6px;padding:7px 9px}button{cursor:pointer}.tablewrap{max-height:600px;overflow:auto;border:1px solid #2a3039;border-radius:8px}table{width:100%;border-collapse:collapse;font-size:12px}th{position:sticky;top:0;background:#171a20;color:#9aa0a6;text-align:left;padding:8px;border-bottom:1px solid #353b45}td{padding:7px 8px;border-bottom:1px solid #242933;white-space:nowrap}td:last-child{white-space:normal;min-width:260px;max-width:540px}tr:hover td{background:#1d222a}.cause{display:grid;grid-template-columns:minmax(150px,260px) 1fr 40px;gap:8px;align-items:center;margin:7px 0}.bar{height:8px;background:#252b34;border-radius:5px;overflow:hidden}.fill{height:100%;background:#8ab4f8}.footer{margin-top:16px;color:#737a84;font-size:12px}@media(max-width:900px){.grid{grid-template-columns:repeat(2,1fr)}.two{grid-template-columns:1fr}.event{grid-template-columns:55px 1fr 70px}.event .optional{display:none}}");
        sb.AppendLine(".top{flex-wrap:wrap}.card,.two>*{min-width:0}.rank{grid-template-columns:50px minmax(0,1fr) 90px}.rank>span{min-width:0;overflow-wrap:anywhere}.chartscroll,.regionwrap{overflow-x:auto;max-width:100%}.regional-evidence td:last-child{min-width:0;white-space:nowrap}@media(max-width:900px){.grid{grid-template-columns:repeat(2,minmax(0,1fr))}}@media(max-width:520px){main{padding:12px}.cause{grid-template-columns:minmax(100px,1fr) 1fr 32px}.tools>*{max-width:100%}}");
        sb.AppendLine("</style></head><body><main>");

        sb.Append("<div class='top'><div><h1>QualitySessionMeter</h1><div class='muted'>Session report, checks version " + ExposureAssessment.Version + "</div></div><div class='muted'>")
          .Append(H((createdUtc == default ? DateTime.UtcNow : createdUtc).ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture)))
          .AppendLine("</div></div>");

        sb.AppendLine("<div class='grid'>");
        Metric(sb, "Captured", frames.Count.ToString(CultureInfo.InvariantCulture), "");
        Metric(sb, "Accepted", accepted.Length.ToString(CultureInfo.InvariantCulture), "good");
        Metric(sb, "To review", toReview.ToString(CultureInfo.InvariantCulture), "");
        Metric(sb, "Rejected", rejected.ToString(CultureInfo.InvariantCulture), rejected > 0 ? "bad" : "good");
        Metric(sb, "Provisional", provisional.ToString(CultureInfo.InvariantCulture), "");
        Metric(sb, "Frames kept", acceptance.ToString("0", CultureInfo.InvariantCulture) + "%", "", "accepted or to review");
        Metric(sb, "Mean quality", meanQuality.ToString("0", CultureInfo.InvariantCulture), "", "of the frames kept");
        sb.AppendLine("</div>");

        sb.AppendLine("<section class='card section'><h2>Timeline</h2>");
        sb.AppendLine("<div class='legend'><span><i class='dot' style='background:#8ab4f8'></i>Quality</span><span><i class='dot' style='background:#c58af9'></i>Evidence</span><span><i class='dot' style='background:#81c995'></i>Guide RMS</span><span><i class='dot' style='background:#fdd663'></i>Stars Δ</span><span><i class='dot' style='background:#f28b82'></i>Background Δ</span></div>");
        sb.AppendLine($"<div class='legend'><span><b class='reject-key'>REJECTED</b>{H(RejectionVisual.Legend)}</span></div>");
        sb.AppendLine("<div class='chartscroll'>" + BuildTimeline(frames) + "</div>");
        sb.AppendLine("</section>");

        sb.AppendLine("<div class='two section'>");
        sb.AppendLine("<section class='card'><h2>Best frames</h2>");
        Ranking(sb, best);
        sb.AppendLine("</section><section class='card'><h2>Weakest accepted frames</h2>");
        Ranking(sb, worst);
        sb.AppendLine("</section></div>");

        sb.AppendLine("<div class='two section'>");
        sb.AppendLine("<section class='card'><h2>Events</h2>");
        if (events.Count == 0) sb.AppendLine("<div class='muted'>No frame was rejected, marked for review or left unassessed.</div>");
        foreach (var e in events) {
            sb.Append("<div class='event'><b>").Append(H(e.Id)).Append("</b><span>").Append(H(e.TypeText)).Append("</span><span class='optional'>")
              .Append(H(e.PrimaryCause)).Append("</span><span>").Append(e.AffectedFrames).Append(" frames</span><span class='pill'>")
              .Append(H(e.SeverityText)).AppendLine("</span></div>");
        }
        sb.AppendLine("</section><section class='card'><h2>Why frames were rejected or marked for review</h2>");
        Causes(sb, frames);
        sb.AppendLine("</section></div>");

        sb.AppendLine("<section class='card section'><h2>All frames</h2>");
        sb.AppendLine("<div class='tools'><input id='q' placeholder='Search file name or reason' aria-label='Search file name or reason' oninput='filterRows()'><select id='status' aria-label='Show one verdict' onchange='filterRows()'><option value=''>All verdicts</option><option>ACCEPTED</option><option>ACCEPTED (REVIEW)</option><option>PROVISIONAL</option><option>REJECTED</option><option>REJECTED (MONITOR ONLY)</option><option>NOT ASSESSED</option></select><button onclick=\"sortRows('frame')\">Sort by frame number</button><button onclick=\"sortRows('quality')\">Sort by quality, best first</button></div>");
        sb.AppendLine("<div class='tablewrap'><table id='frames'><thead><tr><th>#</th><th>File</th><th>Verdict</th><th>Quality</th><th>Evidence</th><th>Guide RMS</th><th>Guide pattern</th><th>Trend</th><th>Stars</th><th>Sky</th><th>Star width</th><th>Halo</th><th>Signal to noise</th><th>In words</th></tr></thead><tbody>");
        foreach (var f in frames) {
            string search = $"{f.FileName} {f.StatusLabel} {f.ReasonText} {f.GuidePatternText} {f.TrendText}".ToLowerInvariant();
            string causeIcon = RejectionVisual.GetIcons(f);
            string decision = !string.IsNullOrWhiteSpace(f.DecisionSummary) ? f.DecisionSummary : f.ReasonText;
            string causeText = string.IsNullOrWhiteSpace(causeIcon) ? decision : $"[{causeIcon}] {decision}";
            sb.Append("<tr data-frame='").Append(f.FrameIndex).Append("' data-quality='").Append(N(f.OverallQuality)).Append("' data-status='").Append(A(f.StatusLabel)).Append("' data-search='").Append(A(search)).Append("'>")
              .Append("<td>").Append(f.FrameIndex).Append("</td><td>").Append(H(f.FileName)).Append("</td><td>").Append(H(f.StatusLabel)).Append("</td><td>").Append(H(f.QualityText)).Append("</td><td>").Append(H(f.ConfidenceText)).Append("</td><td>").Append(H(f.GuideRmsText)).Append("</td><td title='").Append(A(f.GuidePatternDetail)).Append("'>").Append(H(f.GuidePatternText)).Append("</td><td>").Append(H(f.TrendText)).Append("</td><td>").Append(H(f.StarDeltaText)).Append("</td><td>").Append(H(f.BackgroundDeltaText)).Append("</td><td>").Append(H(f.StarWidthRatioText)).Append("</td><td>").Append(H(f.ImageEvidence.HaloComparable ? f.HaloText : "")).Append("</td><td>").Append(H(f.ImageEvidence.SignalToNoiseComparable ? f.SignalToNoiseText : "")).Append("</td><td>").Append(H(causeText)).Append(StarProof(f)).AppendLine("</td></tr>");
        }
        sb.AppendLine("</tbody></table></div></section>");
        sb.AppendLine("<div class='footer'>Timeline markers: " + H(RejectionVisual.Legend) + ". A change in sky background alone never rejects a frame. Star measurements come from five sampled regions, not from every pixel.</div>");
        sb.AppendLine("<script>function filterRows(){const q=document.getElementById('q').value.toLowerCase(),s=document.getElementById('status').value;document.querySelectorAll('#frames tbody tr').forEach(r=>r.style.display=(!q||r.dataset.search.includes(q))&&(!s||r.dataset.status===s)?'':'none')}function sortRows(k){const b=document.querySelector('#frames tbody');[...b.rows].sort((a,c)=>k==='quality'?Number(c.dataset.quality)-Number(a.dataset.quality):Number(a.dataset.frame)-Number(c.dataset.frame)).forEach(r=>b.appendChild(r))}</script>");
        sb.AppendLine("</main></body></html>");

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(path, sb.ToString(), new UTF8Encoding(false));
    }

    private static string StarProof(FrameQualityResult frame) {
        var e=frame.ImageEvidence;
        string metrics="";
        if(e.Attempted) {
            string state=e.PhotometryState switch {
                PhotometryState.Reliable=>"Measured",PhotometryState.SpatiallyVariable=>"Uneven signal",
                PhotometryState.ReferenceLearning=>"Reference learning",PhotometryState.InsufficientMatches=>"Comparison unavailable",_=>"Not measured"
            };
            metrics="<p>Stellar signal: "+H(state)+" · "+e.PhotometryRegionsMeasured+"/"+e.PhotometryRegionsExpected+" sampled regions</p>";
            if(e.ExpectedReferenceStars>0)metrics+="<p>Reference stars: "+e.ExpectedReferenceStars+" · no longer detected: "+e.MissingReferenceStars+"</p>";
            if(e.SpatialSignalInconsistent)metrics+="<p>Stellar signal varies between sampled regions or stars.</p>";
            if(e.ShapeReferenceVerified)metrics+="<p>Stable peripheral elongation · "+e.StableOpticalRegions+" regions.</p>";
            var context = new[] { frame.CameraOffset>=0?"Offset "+frame.CameraOffset:"",frame.ReadoutModeIndex>=0?"Readout "+frame.ReadoutModeIndex:"",
                frame.ImageWidth>0&&frame.ImageHeight>0?frame.ImageWidth+" × "+frame.ImageHeight:"",frame.PierSide };
            if(context.Any(x=>!string.IsNullOrEmpty(x)))metrics+="<p>"+H(string.Join(" · ",context.Where(x=>!string.IsNullOrEmpty(x))))+"</p>";
            if(e.Regions.Length>0) {
                metrics+="<div class='regionwrap'><table class='regional-evidence'><thead><tr><th>Region</th><th>Signal</th><th>Eccentricity / reference</th><th>Stars / reference</th><th>Not detected</th><th>Sky ADU</th><th>Noise ADU</th></tr></thead><tbody>";
                foreach(var region in e.Regions.OrderBy(r=>r.RegionId))metrics+="<tr><td>"+(region.RegionId==0?"Center":"Outer "+region.RegionId)+"</td><td>"
                    +(region.PhotometryAvailable?H(region.RelativeFlux.ToString("P0",CultureInfo.InvariantCulture)):"Unavailable")+"</td><td>"
                    +H(Finite(region.Eccentricity)?region.Eccentricity.ToString("0.00",CultureInfo.InvariantCulture):"N/A")+" / "
                    +H(Finite(region.ShapeReferenceEccentricity)?region.ShapeReferenceEccentricity.ToString("0.00",CultureInfo.InvariantCulture):"N/A")
                    +(region.ShapeReferenceFrames>0?"<br><small>"+region.ShapeReferenceFrames+" prior frames</small>":"")+"</td><td>"
                    +region.MatchedStars+" / "+region.ExpectedReferenceStars+"</td><td>"+region.MissingReferenceStars+"</td><td>"+H(Finite(region.Background)?region.Background.ToString("0",CultureInfo.InvariantCulture):"N/A")
                    +"</td><td>"+H(Finite(region.Noise)?region.Noise.ToString("0.0",CultureInfo.InvariantCulture):"N/A")+"</td></tr>";
                metrics+="</tbody></table></div><p>Five sampled regions; not a measurement of every pixel.</p>";
            }
        }
        var proof = frame.ImageEvidence.PreviewPngBase64;
        if (string.IsNullOrEmpty(proof) || proof.Length > 50000 || !System.Text.RegularExpressions.Regex.IsMatch(proof, @"^[A-Za-z0-9+/=]+$"))
            return string.IsNullOrEmpty(metrics)?"":"<details style='white-space:normal;max-width:620px'><summary>Stellar measurements</summary>"+metrics+"</details>";
        var extended = frame.ImageEvidence.ExtendedPreviewPngBase64;
        var wide = !string.IsNullOrEmpty(extended) && extended.Length < 100000 && System.Text.RegularExpressions.Regex.IsMatch(extended,@"^[A-Za-z0-9+/=]+$")
            ? "<p>Extended stellar profile</p><img style='width:290px;max-width:100%;image-rendering:pixelated' alt='Extended stellar profile' src='data:image/png;base64,"+extended+"'>" : "";
        return "<details style='white-space:normal;max-width:620px'><summary>Stellar measurements</summary>"+metrics+"<img style='width:405px;max-width:100%;image-rendering:pixelated' alt='Measured stellar evidence' src='data:image/png;base64," + proof + "'><p>" + H(frame.ImageEvidence.PreviewCaption) + "</p>"+wide+"<p>"+H(frame.ImageEvidence.Detail)+"</p></details>";
    }
    private static string BuildTimeline(IReadOnlyList<FrameQualityResult> frames) {
        const int width = 1320, height = 414, left = 46, right = 14, top = 48, band = 105, gap = 16;
        int plotW = width - left - right;
        var sb = new StringBuilder();
        sb.Append($"<svg viewBox='0 0 {width} {height}' style='min-width:820px;width:100%;height:auto;background:#101318;border-radius:8px'>");
        Band(sb, left, top, plotW, band, "Quality / Evidence");
        Band(sb, left, top + band + gap, plotW, band, "Guide RMS");
        Band(sb, left, top + 2 * (band + gap), plotW, band, "Stars Δ / Background Δ");
        if (frames.Count > 0) {
            double guideMax = Math.Max(2.0, frames.Where(x => Finite(x.GuideRmsArcsec)).Select(x => x.GuideRmsArcsec).DefaultIfEmpty(2).Max() * 1.1);
            Line(sb, frames, left, top, plotW, band, x => x.OverallQuality, 0, 100, "#8ab4f8", false);
            Line(sb, frames, left, top, plotW, band, x => x.ConfidenceScore, 0, 100, "#c58af9", true);
            Line(sb, frames, left, top + band + gap, plotW, band, x => x.GuideRmsArcsec, 0, guideMax, "#81c995", false);
            Line(sb, frames, left, top + 2 * (band + gap), plotW, band, x => x.StarDeviationPercent, -50, 50, "#fdd663", false);
            Line(sb, frames, left, top + 2 * (band + gap), plotW, band, x => x.BackgroundDeviationPercent, -50, 50, "#f28b82", false);
            RejectionMarkers(sb, frames, left, top, plotW, height - top);
        }
        sb.Append("</svg>");
        return sb.ToString();
    }

    private static void RejectionMarkers(
        StringBuilder sb,
        IReadOnlyList<FrameQualityResult> frames,
        double left,
        double top,
        double width,
        double plotHeight) {

        for (int i = 0; i < frames.Count; i++) {
            var frame = frames[i];
            if (frame.Status != FrameStatus.Rejected && frame.Status != FrameStatus.Error) continue;

            double x = frames.Count == 1 ? left + width / 2 : left + i * width / (frames.Count - 1.0);
            string icons = frame.Status == FrameStatus.Error ? RejectionVisual.ErrorIcon : RejectionVisual.GetIcons(frame);
            string tooltip = RejectionVisual.GetTooltip(frame);
            int channelCount = Math.Max(1, Math.Min(3, frame.RejectReasons?.Count ?? 1));
            double badgeWidth = 22 + channelCount * 18;
            double badgeY = frame.FrameIndex % 2 == 0 ? 4 : 25;
            double badgeX = x - badgeWidth / 2;

            sb.Append("<g class='rejection-marker'><title>").Append(H(tooltip)).Append("</title>")
              .Append("<rect x='").Append((x - 2.5).ToString("0.##", CultureInfo.InvariantCulture)).Append("' y='").Append(top.ToString("0.##", CultureInfo.InvariantCulture))
              .Append("' width='5' height='").Append(plotHeight.ToString("0.##", CultureInfo.InvariantCulture)).Append("' fill='#f28b82' opacity='.18'/>")
              .Append("<line x1='").Append(x.ToString("0.##", CultureInfo.InvariantCulture)).Append("' y1='").Append(top.ToString("0.##", CultureInfo.InvariantCulture))
              .Append("' x2='").Append(x.ToString("0.##", CultureInfo.InvariantCulture)).Append("' y2='").Append((top + plotHeight).ToString("0.##", CultureInfo.InvariantCulture)).Append("' stroke='#ff7b72' stroke-width='1.6'/>")
              .Append("<rect x='").Append(badgeX.ToString("0.##", CultureInfo.InvariantCulture)).Append("' y='").Append(badgeY.ToString("0.##", CultureInfo.InvariantCulture))
              .Append("' width='").Append(badgeWidth.ToString("0.##", CultureInfo.InvariantCulture)).Append("' height='19' rx='5' fill='#542329' stroke='#f28b82'/>")
              .Append("<text x='").Append(x.ToString("0.##", CultureInfo.InvariantCulture)).Append("' y='").Append((badgeY + 14).ToString("0.##", CultureInfo.InvariantCulture))
              .Append("' text-anchor='middle' fill='#fff' font-size='13' font-family='Segoe UI Emoji,Segoe UI,sans-serif'>").Append(H(icons)).Append("</text></g>");
        }
    }

    private static void Band(StringBuilder sb, int left, int top, int width, int height, string title) {
        sb.Append($"<rect x='{left}' y='{top}' width='{width}' height='{height}' fill='#12161c' stroke='#2a3039'/><line x1='{left}' y1='{top + height / 2}' x2='{left + width}' y2='{top + height / 2}' stroke='#30363d'/><text x='{left + 6}' y='{top + 14}' fill='#9aa0a6' font-size='11' font-family='Segoe UI'>{H(title)}</text>");
    }

    private static void Line(StringBuilder sb, IReadOnlyList<FrameQualityResult> frames, double left, double top, double width, double height, Func<FrameQualityResult,double> selector, double min, double max, string color, bool dash) {
        var segment = new List<string>();
        void Flush() { if (segment.Count > 0) { sb.Append($"<polyline points='{string.Join(" ", segment)}' fill='none' stroke='{color}' stroke-width='2' {(dash ? "stroke-dasharray='5 4'" : "")}/>"); segment.Clear(); } }
        for (int i = 0; i < frames.Count; i++) {
            double v = selector(frames[i]);
            if (!Finite(v)) { Flush(); continue; }
            v = Math.Clamp(v, min, max);
            double x = frames.Count == 1 ? left + width / 2 : left + i * width / (frames.Count - 1.0);
            double y = top + height * (1 - (v - min) / Math.Max(0.000001, max - min));
            segment.Add(string.Create(CultureInfo.InvariantCulture, $"{x:0.##},{y:0.##}"));
        }
        Flush();
    }

    private static void Ranking(StringBuilder sb, IReadOnlyList<FrameQualityResult> frames) {
        if (frames.Count == 0) { sb.AppendLine("<div class='muted'>No accepted frames yet.</div>"); return; }
        foreach (var f in frames) sb.Append("<div class='rank'><span>#").Append(f.FrameIndex).Append("</span><span>").Append(H(f.FileName)).Append("</span><b>Quality ").Append(H(f.QualityText)).AppendLine("</b></div>");
    }

    private static void Causes(StringBuilder sb, IReadOnlyList<FrameQualityResult> frames) {
        // One frame can fail several rules; each failed rule and review finding is counted once per frame.
        var groups = frames
            .SelectMany(x => x.Status == FrameStatus.Rejected ? x.RejectReasons.Distinct().Select(QualityVocabulary.ReasonLabel)
                : x.Status == FrameStatus.Warning ? x.ReviewReasons.Distinct().Select(r => QualityVocabulary.ReasonLabel(r) + " (review)")
                : x.Status == FrameStatus.Error ? new[] { "Not assessed" } : Array.Empty<string>())
            .GroupBy(x => x).Select(x => (Name: x.Key, Count: x.Count())).OrderByDescending(x => x.Count).ToArray();
        if (groups.Length == 0) { sb.AppendLine("<div class='muted'>No failed rules or review findings.</div>"); return; }
        int max = groups.Max(x => x.Count);
        foreach (var g in groups) sb.Append("<div class='cause'><span>").Append(H(g.Name)).Append("</span><div class='bar'><div class='fill' style='width:").Append((100.0 * g.Count / max).ToString("0.0", CultureInfo.InvariantCulture)).Append("%'></div></div><b>").Append(g.Count).AppendLine("</b></div>");
    }

    private static void Metric(StringBuilder sb, string title, string value, string cls, string note = "") => sb.Append("<div class='card'><div class='label'>").Append(H(title)).Append("</div><div class='big ").Append(cls).Append("'>").Append(H(value)).Append("</div>")
        .Append(note.Length > 0 ? "<div class='note'>" + H(note) + "</div>" : "").AppendLine("</div>");
    private static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
    private static string N(double v) => Finite(v) ? v.ToString("0.####", CultureInfo.InvariantCulture) : "";
    private static string H(string v) => WebUtility.HtmlEncode(v ?? "");
    private static string A(string v) => H(v).Replace("'", "&#39;");
}
