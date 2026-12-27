// Opens the phone page and the session report made by QualitySessionMeter.VisualCheck in a real browser.
// Usage: node tools/visual/render-web.mjs <folder written by VisualCheck>
import { chromium } from 'playwright';
import { readFile, readdir } from 'node:fs/promises';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

const folder = path.resolve(process.argv[2] || 'visual-output');
const page = await readFile(path.join(folder, 'dashboard.html'), 'utf8');
const snapshot = JSON.parse(await readFile(path.join(folder, 'snapshot.json'), 'utf8'));
const report = (await readdir(path.join(folder, 'report'), { recursive: true })).find(f => f.endsWith('.html'));

const start = Date.parse('2026-12-07T22:00:00Z');
snapshot.guidingLive = { hasData: true, windowSeconds: 120, rmsTotalArcsec: .52, maxExcursionArcsec: 1.9, series: Array.from({ length: 60 }, (_, i) => ({
  timestampUtc: new Date(start + i * 2000).toISOString(), raArcsec: Math.sin(i / 4) * .5 + (i === 40 ? 1.7 : 0), decArcsec: Math.cos(i / 5) * .35 })) };
snapshot.preview = { available: true, capturedUtc: '2026-12-07T22:04:00Z', generation: 1 };

const browser = await chromium.launch();
const sky = await browser.newPage({ viewport: { width: 900, height: 600 } });
await sky.setContent('<canvas width=900 height=600></canvas><style>body{margin:0;background:#0b0f14}</style><script>const c=document.querySelector("canvas").getContext("2d");c.fillStyle="#fff";let s=7;const r=()=>(s=s*16807%2147483647)/2147483647;for(let i=0;i<400;i++){c.globalAlpha=r();c.beginPath();c.arc(r()*900,r()*600,r()*r()*3,0,7);c.fill()}</script>');
const image = await sky.screenshot(); await sky.close();

function expect(ok, what) { if (!ok) throw new Error(what); }

// WCAG AA on the text as drawn, in the colours the browser resolved.
const unreadable = () => {
  const parse = c => c.match(/[\d.]+/g).map(Number), light = c => parse(c).slice(0, 3).map(v => (v /= 255) <= .03928 ? v / 12.92 : ((v + .055) / 1.055) ** 2.4).reduce((a, v, i) => a + v * [.2126, .7152, .0722][i], 0);
  return [...document.querySelectorAll('body *')].filter(e => e.checkVisibility() && [...e.childNodes].some(n => n.nodeType === 3 && n.data.trim()) && !['SCRIPT', 'STYLE', 'TITLE', 'OPTION'].includes(e.tagName.toUpperCase())).map(e => {
    let at = e; while (at && (parse(getComputedStyle(at).backgroundColor)[3] ?? 1) === 0) at = at.parentElement;
    const style = getComputedStyle(e), a = light(e.closest('svg') ? style.fill : style.color), b = light(at ? getComputedStyle(at).backgroundColor : 'rgb(255,255,255)');
    return [(Math.max(a, b) + .05) / (Math.min(a, b) + .05), e.textContent.trim().slice(0, 40)];
  }).filter(([ratio]) => ratio < 4.5).map(([ratio, text]) => ratio.toFixed(1) + ' ' + text);
};

async function open(viewport) {
  const context = await browser.newContext({ viewport });
  const tab = await context.newPage(); tab.problems = [];
  tab.on('pageerror', e => tab.problems.push(e.message));
  await tab.route('http://qsm.local/**', route => {
    const url = new URL(route.request().url()).pathname;
    if (url === '/') return route.fulfill({ contentType: 'text/html; charset=utf-8', body: page });
    if (url.endsWith('snapshot')) return route.fulfill({ contentType: 'application/json', body: JSON.stringify(snapshot) });
    if (url.endsWith('preview.jpg')) return route.fulfill({ contentType: 'image/png', body: image });
    return route.fulfill({ status: 404, body: '' });
  });
  return tab;
}

for (const [name, viewport] of Object.entries({ desktop: { width: 1280, height: 900 }, phone: { width: 390, height: 844 } })) {
  const tab = await open(viewport);
  await tab.goto('http://qsm.local/'); await tab.locator('#preview').waitFor({ state: 'visible' });
  const total = snapshot.frames.length;
  expect(await tab.locator('#checks > div').count() === 6, 'the last frame shows its six checks');
  expect(await tab.locator('#strip rect.bar').count() === total && await tab.locator('#list li').count() === total, 'every frame is in the strip and in the list');
  expect(await tab.locator('#guide polyline').count() === 2 && await tab.locator('#guide').isVisible(), 'the guiding graph is drawn');
  const rejected = snapshot.frames.filter(f => f.statusLabel.startsWith('REJECTED')).length;
  expect(rejected > 0 && await tab.locator('#strip rect[fill="var(--bad)"]').count() === rejected && await tab.locator('#list i.REJECTED').count() === rejected, 'rejected frames are red');
  expect(await tab.evaluate(() => document.documentElement.scrollWidth <= innerWidth), name + ' does not scroll sideways');
  expect(await tab.evaluate(() => [...document.querySelectorAll('button,select')].filter(e => e.checkVisibility() && e.getBoundingClientRect().height < 44).length) === 0, 'controls are at least 44 px tall');
  let faint = await tab.evaluate(unreadable); expect(faint.length === 0, 'faint text: ' + faint.join('; '));
  await tab.screenshot({ path: path.join(folder, `web-${name}.png`), fullPage: true });
  await tab.locator('#list button').nth(3).press('Enter');
  expect(await tab.locator('#which').textContent() === 'Frame ' + snapshot.frames[total - 4].frameIndex, 'a frame chosen in the list is explained above');
  await tab.waitForTimeout(3300);
  expect((await tab.locator('#which').textContent()).startsWith('Frame ') && await tab.evaluate(() => document.activeElement.dataset.frame) != null, 'the choice and the focus survive a refresh');
  await tab.locator('#back').click(); expect(await tab.locator('#which').textContent() === 'Last frame', 'back to the last frame');
  await tab.locator('#filter').selectOption('REJECTED');
  expect(await tab.locator('#list li').count() === snapshot.frames.filter(f => f.statusLabel.startsWith('REJECTED')).length, 'the list can show one verdict');
  await tab.locator('#filter').selectOption(''); await tab.locator('#night').click();
  faint = await tab.evaluate(unreadable); expect(faint.length === 0, 'faint text in red light: ' + faint.join('; '));
  if (name === 'phone') await tab.screenshot({ path: path.join(folder, 'web-phone-red.png') });
  expect(tab.problems.length === 0, tab.problems.join('\n')); await tab.context().close();
}

const tricky = structuredClone(snapshot); const saved = snapshot.currentFrame;
snapshot.currentFrame = { ...tricky.currentFrame, why: '<img src=x onerror=boom()>', fileName: '<script>boom()</script>', starProofPng: '" onerror="boom()' };
snapshot.frames[snapshot.frames.length - 1] = snapshot.currentFrame;
let tab = await open({ width: 800, height: 800 }); await tab.goto('http://qsm.local/'); await tab.locator('#checks > div').first().waitFor();
expect((await tab.locator('#why').textContent()).startsWith('<img') && await tab.locator('#why img, #file script').count() === 0 && !await tab.locator('#proof').isVisible() && !tab.problems.length, 'names are shown as text, never as markup');
await tab.context().close(); snapshot.currentFrame = saved;
Object.assign(snapshot, { frames: [], currentFrame: null, summary: { captured: 0 }, preview: { available: false }, guidingLive: { hasData: false, series: [] } });
tab = await open({ width: 390, height: 844 }); await tab.goto('http://qsm.local/'); await tab.waitForFunction(() => document.getElementById('live').textContent === 'Live');
expect(await tab.locator('#empty').isVisible() && !tab.problems.length, 'an empty session says so'); await tab.screenshot({ path: path.join(folder, 'web-empty.png') }); await tab.context().close();

tab = await browser.newPage({ viewport: { width: 1280, height: 900 } }); const problems = []; tab.on('pageerror', e => problems.push(e.message));
await tab.goto(pathToFileURL(path.join(folder, 'report', report)).href);
const faint = await tab.evaluate(unreadable); expect(faint.length === 0, 'faint text in the report: ' + faint.join('; '));
await tab.screenshot({ path: path.join(folder, 'report.png') });
await tab.locator('#order').selectOption('quality');
const order = await tab.locator('#frames tbody').evaluateAll(rows => rows.map(r => r.dataset.quality).filter(Boolean).map(Number));
expect(order.every((q, i) => !i || q >= order[i - 1]), 'the report can start from the worst frame');
await tab.locator('#verdict').selectOption('REJECTED'); await tab.locator('#frames tbody:visible summary').first().click();
expect(await tab.locator('#frames tbody:visible .checks > div').first().isVisible(), 'a frame opens its measurements');
await tab.locator('#frames').scrollIntoViewIfNeeded(); await tab.screenshot({ path: path.join(folder, 'report-frame.png'), fullPage: true });
expect(problems.length === 0, problems.join('\n'));
await browser.close();
console.log('The phone page and the report work and can be read.');
