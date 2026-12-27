namespace NINA.Plugin.QualitySessionMeter.Core;

internal static class WebDashboardPage {
    public const string Html = """
<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1,viewport-fit=cover">
<meta name="theme-color" content="#14181c">
<title>QualitySessionMeter</title>
<style>
:root{color-scheme:dark;--bg:#14181c;--card:#1c2227;--line:#3d474f;--text:#eceff1;--soft:#b6c0c7;--ok:#2e9e5b;--review:#b7791f;--bad:#e05252;--none:#7d858c;--ra:#7fb2ff;--dec:#ffb36b}
:root.night{--bg:#000;--card:#0d0000;--line:#5a1a16;--text:#ff6b5e;--soft:#e0564b;--ok:#7a2620;--review:#b03a30;--bad:#ff6b5e;--none:#5a1a16;--ra:#ff6b5e;--dec:#b03a30}
*{box-sizing:border-box}
body{margin:0;background:var(--bg);color:var(--text);font:15px/1.45 "Segoe UI",system-ui,-apple-system,sans-serif}
main{max-width:1180px;margin:auto;padding:12px;display:grid;gap:12px}
@media(min-width:900px){main{grid-template-columns:3fr 2fr;padding:20px}.wide{grid-column:1/-1}}
header{display:flex;flex-wrap:wrap;align-items:center;gap:6px 14px}
h1{font-size:18px;margin:0;font-weight:600}
h2{font-size:15px;margin:0 0 6px;font-weight:600}
section{background:var(--card);border:1px solid var(--line);border-radius:6px;padding:14px;min-width:0}
p{margin:0}.soft{color:var(--soft);font-size:13px}.wrap{overflow-wrap:anywhere}
button,select{font:inherit;color:var(--text);background:var(--bg);border:1px solid var(--none);border-radius:4px;min-height:44px;padding:0 14px;cursor:pointer}
button:hover,select:hover{border-color:var(--text)}
:focus-visible{outline:3px solid var(--text);outline-offset:2px}
.push{margin-left:auto}
.swatch{display:inline-block;width:12px;height:12px;border-radius:2px;flex:none;background:var(--none)}
.ACCEPTED,.Passed{background:var(--ok)}.WARNING,.Review{background:var(--review)}.REJECTED,.Rejected{background:var(--bad)}
.verdict{display:flex;align-items:center;gap:10px;font-size:22px;font-weight:600;margin:2px 0}
.verdict .swatch{width:18px;height:18px}
.head{display:flex;gap:16px;justify-content:space-between;align-items:flex-start}
.score{text-align:right;flex:none}.score b{display:block;font-size:28px;line-height:1.1}
.checks{display:grid;grid-template-columns:repeat(auto-fit,minmax(165px,1fr));gap:0 16px;margin:14px 0 0}
.checks>div{border-top:1px solid var(--line);padding:8px 0}
.checks dt{display:flex;justify-content:space-between;gap:8px;font-size:13px;font-weight:600}
.checks dt span{display:flex;align-items:center;gap:6px;font-weight:400}
.checks dd{margin:2px 0 0;font-size:17px}.checks dd.soft{font-size:13px}
.counts{display:flex;flex-wrap:wrap;gap:4px 18px;margin:8px 0}.counts span{display:flex;align-items:center;gap:7px}
svg{display:block;width:100%}svg text{fill:var(--text);font-size:12px}
#strip rect.bar{cursor:pointer}
.proof{width:min(405px,100%);image-rendering:pixelated;display:block;margin-top:10px}
#preview{width:100%;border-radius:4px;margin-top:8px}
.night #preview,.night .proof{filter:grayscale(1) sepia(1) saturate(6) hue-rotate(-50deg) brightness(.7)}
#list{list-style:none;margin:10px 0 0;padding:0}
#list button{width:100%;display:grid;grid-template-columns:44px 14px minmax(0,1fr) 40px;gap:10px;align-items:center;text-align:left;border:0;border-top:1px solid var(--line);border-radius:0;background:none;padding:8px 6px}
#list button:hover,#list button[aria-pressed=true]{background:var(--bg)}
#list .q{text-align:right}
[hidden]{display:none!important}
</style>
</head>
<body>
<main>
<header class="wide"><h1>QualitySessionMeter</h1><span class="soft" id="live" role="status">Connecting</span><button type="button" class="push" id="night" aria-pressed="false">Red light</button></header>
<section id="frameCard">
  <div class="head"><div><p class="soft" id="which">Last frame</p><p class="verdict"><span class="swatch" id="swatch"></span><span id="verdict">No frame yet</span></p></div><div class="score" id="scoreBox" hidden><span class="soft">Quality</span><b id="score"></b></div></div>
  <p id="why">The first LIGHT frame saved by N.I.N.A. will appear here.</p>
  <p class="soft wrap" id="file"></p>
  <dl class="checks" id="checks"></dl>
  <img class="proof" id="proof" alt="Typical star of this frame, enlarged, and six of its stars" hidden>
  <p style="margin-top:12px" id="backBox" hidden><button type="button" id="back">Show the last frame</button></p>
</section>
<section>
  <h2>Last image</h2><p class="soft" id="previewText">No image yet.</p>
  <img id="preview" alt="The last LIGHT frame saved, stretched for viewing" hidden>
</section>
<section>
  <h2>This session</h2><p id="summary">No frame yet.</p>
  <div class="counts" id="counts"></div>
  <svg id="strip" viewBox="0 0 700 130" role="img" aria-label="One bar per frame, as tall as its quality"></svg>
  <p class="soft">One bar per frame, as tall as its quality. Letters: G guiding, S star shape, W star width, C clouds and sky, H halo, L low signal weight, ? to review.</p>
</section>
<section>
  <h2>Guiding now</h2><p id="guideText">No guiding data.</p>
  <svg id="guide" viewBox="0 0 700 170" role="img" aria-label="Guiding error of the last minutes" hidden></svg>
  <p class="counts soft" id="guideKey" hidden><span><i class="swatch" style="background:var(--ra)"></i>Right ascension</span><span><i class="swatch" style="background:var(--dec)"></i>Declination</span></p>
</section>
<section class="wide">
  <div class="head"><h2>Frames</h2><select id="filter" aria-label="Frames to list"><option value="">All frames</option><option value="REJECTED">Rejected</option><option value="WARNING">To review</option><option value="ACCEPTED">Accepted</option></select></div>
  <ul id="list"></ul><p class="soft" id="empty">No frame yet.</p>
</section>
</main>
<script>
const $=id=>document.getElementById(id),SVG='http://www.w3.org/2000/svg';
const finite=v=>typeof v==='number'&&Number.isFinite(v);
const base=f=>String(f?.status||'').split(' ')[0].replace('WOULD','REJECTED');
let data=null,picked=null,previewKey=null,previewUrl=null,loading=false;
function make(tag,cls,text){const e=document.createElement(tag);if(cls)e.className=cls;if(text!=null)e.textContent=text;return e}
function draw(tag,attributes,text){const e=document.createElementNS(SVG,tag);for(const k in attributes)e.setAttribute(k,attributes[k]);if(text!=null)e.textContent=text;return e}
function count(n,one,many){return n+' '+(n===1?one:many)}
function shown(){const frames=data?.frames||[];return frames.find(f=>f.frameIndex===picked)||data?.currentFrame||frames[frames.length-1]||null}
function pick(index){picked=index===data?.currentFrame?.frameIndex?null:index;render();$('frameCard').scrollIntoView({block:'nearest'})}
function renderFrame(){
  const f=shown();if(!f)return;
  const last=f.frameIndex===data.currentFrame?.frameIndex;
  $('which').textContent=last?'Last frame':'Frame '+f.frameIndex;$('backBox').hidden=last;
  $('swatch').className='swatch '+base(f);$('verdict').textContent=f.statusLabel||base(f);
  $('why').textContent=f.why||f.decisionSummary||'';
  $('file').textContent=[f.target,f.filter,f.fileName].filter(Boolean).join(', ');
  $('scoreBox').hidden=!finite(f.quality);$('score').textContent=finite(f.quality)?Math.round(f.quality):'';
  $('checks').replaceChildren(...(f.checks||[]).map(c=>{const box=make('div'),name=make('dt',null,c.name),state=make('span');
    state.append(make('i','swatch '+c.state),c.stateText);name.append(state);box.append(name,make('dd',null,c.value),make('dd','soft',c.note));return box}));
  const png=f.starProofPng;$('proof').hidden=!png||!/^[A-Za-z0-9+/=]+$/.test(png);if(!$('proof').hidden)$('proof').src='data:image/png;base64,'+png;
}
function renderSession(){
  const s=data.summary||{},frames=data.frames||[];
  $('summary').textContent=s.captured?count(s.captured,'frame','frames')+(s.usable+s.rejected?', '+Math.round(s.acceptanceRate)+'% of the judged ones kept.':'.'):data.mode?.enabled===false?'QSM is turned off in N.I.N.A.':'No frame yet.';
  const parts=[['ACCEPTED',s.accepted,'accepted',1],['WARNING',s.warning,'to review',1],['REJECTED',s.rejected,'rejected',1],['',s.learning,'provisional',0],['',s.errors,'not assessed',0]];
  $('counts').replaceChildren(...parts.filter(p=>p[3]||p[1]>0).map(p=>{const e=make('span');e.append(make('i','swatch '+p[0]),(p[1]||0)+' '+p[2]);return e}));
  const strip=$('strip'),step=700/Math.max(frames.length,24),current=shown()?.frameIndex;strip.replaceChildren(draw('line',{x1:0,x2:700,y1:112,y2:112,stroke:'var(--line)'}));
  let lastText=-20;
  frames.forEach((f,i)=>{const tall=finite(f.quality)?Math.max(4,f.quality*.9):20,x=i*step,kind=base(f);
    const bar=draw('rect',{class:'bar',x:x+step*.08,width:step*.84,y:112-tall,height:tall,fill:'var(--'+({ACCEPTED:'ok',WARNING:'review',REJECTED:'bad'}[kind]||'none')+')'});
    if(f.frameIndex===current){bar.setAttribute('stroke','var(--text)');bar.setAttribute('stroke-width','2')}
    bar.append(draw('title',{},'Frame '+f.frameIndex+', '+(f.statusLabel||kind)+'. '+(f.why||'')));bar.addEventListener('click',()=>pick(f.frameIndex));strip.append(bar);
    const letters=kind==='REJECTED'?f.markerCodes:kind==='WARNING'?'?':'';
    if(letters&&x-lastText>=9*letters.length){strip.append(draw('text',{x:x+step/2,y:12,'text-anchor':'middle'},letters));lastText=x}
    if(i===0||i===frames.length-1&&step*i>40)strip.append(draw('text',{x:x+step/2,y:127,'text-anchor':i?'end':'start'},f.frameIndex))});
}
function renderGuide(){
  const g=data.guidingLive||{},series=g.series||[],has=series.length>1;for(const id of ['guide','guideKey'])$(id).toggleAttribute('hidden',!has);
  if(!has){$('guideText').textContent='No guiding data.';return}
  $('guideText').textContent='Average error '+(finite(g.rmsTotalArcsec)?g.rmsTotalArcsec.toFixed(2)+'"':'N/A')+', largest '+(finite(g.maxExcursionArcsec)?g.maxExcursionArcsec.toFixed(1)+'"':'N/A')+' in the last '+count(Math.round((g.windowSeconds||120)/60),'minute','minutes')+'.';
  const top=Math.max(1.5,...series.flatMap(p=>[Math.abs(p.raArcsec||0),Math.abs(p.decArcsec||0)]))*1.1,y=v=>85-v/top*75,plot=$('guide');
  plot.replaceChildren(draw('line',{x1:0,x2:700,y1:85,y2:85,stroke:'var(--line)'}));
  for(const v of [Math.floor(top),-Math.floor(top)])plot.append(draw('line',{x1:30,x2:700,y1:y(v),y2:y(v),stroke:'var(--line)','stroke-dasharray':'4 5'}),draw('text',{x:0,y:y(v)+4},v+'"'));
  for(const [key,color] of [['raArcsec','ra'],['decArcsec','dec']])plot.append(draw('polyline',{fill:'none',stroke:'var(--'+color+')','stroke-width':2,points:series.map((p,i)=>[p[key],i]).filter(p=>finite(p[0])).map(([v,i])=>(30+i*670/(series.length-1)).toFixed(1)+','+y(v).toFixed(1)).join(' ')}));
}
function renderList(){
  const wanted=$('filter').value,rows=(data.frames||[]).filter(f=>!wanted||base(f)===wanted).reverse(),current=shown()?.frameIndex;
  const focused=document.activeElement?.dataset?.frame;
  $('list').replaceChildren(...rows.map(f=>{const row=make('li'),b=make('button');b.type='button';b.dataset.frame=f.frameIndex;b.setAttribute('aria-pressed',f.frameIndex===current);
    const text=make('span');text.append(make('span',null,f.statusLabel||base(f)));if(base(f)!=='ACCEPTED'&&f.why)text.append(make('span','soft wrap',' '+f.why));
    b.append(make('span',null,f.frameIndex),make('i','swatch '+base(f)),text,make('span','q',finite(f.quality)?Math.round(f.quality):''));b.addEventListener('click',()=>pick(f.frameIndex));row.append(b);return row}));
  $('empty').hidden=rows.length>0;$('empty').textContent=data.frames?.length?'No frame with this verdict.':'No frame yet.';
  if(focused)$('list').querySelector('[data-frame="'+focused+'"]')?.focus({preventScroll:true});
}
function render(){if(!data)return;renderFrame();renderSession();renderGuide();renderList()}
async function renderPreview(){
  const p=data.preview||{};if(!p.available){if(!previewUrl)$('previewText').textContent=p.generationError?'This image could not be prepared for viewing. The file is not affected.':'No image yet.';return}
  const key=p.generation??p.imageId;if(key===previewKey||loading)return;loading=true;
  try{const r=await fetch('/dashboard/api/preview.jpg',{cache:'no-store'});if(!r.ok)return;const url=URL.createObjectURL(await r.blob());$('preview').src=url;$('preview').hidden=false;
    if(previewUrl)URL.revokeObjectURL(previewUrl);previewUrl=url;previewKey=key;$('previewText').textContent=p.capturedUtc?'Saved at '+new Date(p.capturedUtc).toLocaleTimeString([],{hour:'2-digit',minute:'2-digit'})+'.':''}
  catch{}finally{loading=false}
}
async function refresh(){
  try{const r=await fetch('/dashboard/api/snapshot',{cache:'no-store'});if(r.status===401){location.reload();return}if(!r.ok)throw 0;
    data=await r.json();render();renderPreview();$('live').textContent=data.available===false?'N.I.N.A. is still starting':'Live'}
  catch{$('live').textContent='N.I.N.A. does not answer. Trying again.'}
  finally{setTimeout(refresh,3000)}
}
function night(on){document.documentElement.classList.toggle('night',on);$('night').setAttribute('aria-pressed',on);$('night').textContent=on?'Normal colours':'Red light';try{localStorage.setItem('qsmNight',on?'1':'')}catch{}}
let stored='';try{stored=localStorage.getItem('qsmNight')}catch{}night(!!stored);
$('night').addEventListener('click',()=>night(!document.documentElement.classList.contains('night')));
$('back').addEventListener('click',()=>{picked=null;render()});$('filter').addEventListener('change',renderList);
refresh();
</script>
</body>
</html>
""";
}
