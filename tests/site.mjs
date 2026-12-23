// The Windows website in a real browser. Needs Node and Playwright: WEB_TOOLS=<folder with node_modules> node tests/site.mjs [pictures folder] [address]
import { createServer } from 'node:http';
import { createRequire } from 'node:module';
import { readFile, readdir } from 'node:fs/promises';
import { extname, join, normalize } from 'node:path';
import { fileURLToPath } from 'node:url';
const { chromium } = createRequire(join(process.env.WEB_TOOLS || process.cwd(), 'x.js'))('playwright');
const root = fileURLToPath(new URL('../site/', import.meta.url)), out = process.argv[2], live = process.argv[3];
let passed = 0, failed = 0;
const ok = (yes, name, got = '') => { if (yes) passed++; else failed++; if (!yes || process.env.ALL) console.log(yes ? 'ok   ' : 'FAIL ', name, got); };

const kinds = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.css': 'text/css', '.svg': 'image/svg+xml', '.png': 'image/png', '.webp': 'image/webp', '.avif': 'image/avif', '.mp4': 'video/mp4', '.vtt': 'text/vtt' };
const server = createServer(async (q, r) => {
  const p = normalize(decodeURIComponent(new URL(q.url, 'http://x').pathname)); const f = join(root, p.endsWith('/') ? p + 'index.html' : p);
  try { const b = await readFile(f); r.writeHead(200, { 'content-type': kinds[extname(f)] || 'application/octet-stream' }).end(b); } catch { r.writeHead(404).end(); }
});
await new Promise((go) => server.listen(0, '127.0.0.1', go));
const base = live || `http://127.0.0.1:${server.address().port}/`;

// ---- the text
const html = await readFile(root + 'index.html', 'utf8');
const version = (await readFile(new URL('../Common.props', import.meta.url), 'utf8')).match(/<VersionPrefix>(.+?)</)[1] + '-' + (await readFile(new URL('../Common.props', import.meta.url), 'utf8')).match(/<VersionSuffix>(.+?)</)[1];
ok([...html.matchAll(/(\d+\.\d+\.\d+-preview\.\d+)/g)].every((m) => m[1] === version), 'every version on the page is ' + version);
ok(!/macOS|Apple|menu bar|MacBook|M4 Max|\.dmg/i.test(html), 'no Mac wording');
ok(!/cdn-cgi|HASHZIP|HASHSETUP|RUNID|"[PS][WH]"/.test(html), 'no placeholder or foreign script left');
for (const m of html.matchAll(/(?:src|href)="\.\/(assets\/[^"]+)"/g)) ok(await readFile(root + m[1]).then(() => true, () => false), 'file exists: ' + m[1]);
for (const [shape, w, h] of [['16x9', 1920, 1080], ['9x16', 1080, 1920]]) for (const end of ['.mp4', '-poster.webp', '.vtt']) { const name = `assets/gaming-windows-${shape}${end}`, b = await readFile(root + name).catch(() => null); ok(b && !b.includes('PLACEHOLDER') && (end !== '.vtt' || b.toString().startsWith('WEBVTT')), 'the real film is there: ' + name); }
ok(!html.includes('PLACEHOLDER'), 'no placeholder in the page');
const ids = new Set([...html.matchAll(/\sid="([^"]+)"/g)].map((m) => m[1])); for (const m of html.matchAll(/href="#([^"]+)"/g)) ok(ids.has(m[1]), 'target exists: #' + m[1]);
const secret = /0x[0-9a-f]{40}|bc1[0-9a-z]{20}/i; for (const f of await readdir(root + 'assets/js')) ok(!secret.test(await readFile(root + 'assets/js/' + f, 'utf8')) || f === 'scene.js', 'no address in ' + f);

const list = JSON.parse(await readFile(new URL('../data/tools.json', import.meta.url), 'utf8')); ok(list.tools.every((t) => html.includes(`href="${t.url}"`) && html.includes('<h4>' + t.name + '</h4>')), 'every tool the app knows is on the page, without scripts');
ok(!/universal fan control|undervolt|guaranteed/i.test(html), 'no promise the app can’t keep');

// ---- the page
const ua = (s) => `Mozilla/5.0 (${s}) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/143.0.0.0 Safari/537.36`;
const people = [['windows', 1440, 900, ua('Windows NT 10.0; Win64; x64'), 'Win32'], ['laptop', 1280, 640, ua('Windows NT 10.0; Win64; x64'), 'Win32'], ['mac', 1280, 800, ua('Macintosh; Intel Mac OS X 10_15_7'), 'MacIntel'], ['phone', 390, 800, ua('Linux; Android 15; Pixel 9'), 'Linux armv81'], ['still', 1280, 800, ua('Windows NT 10.0; Win64; x64'), 'Win32']];
const browser = await chromium.launch({ channel: 'chrome' });
await Promise.all(people.map(async ([who, width, height, userAgent, platform]) => {
  const c = await browser.newContext({ viewport: { width, height }, userAgent, reducedMotion: who === 'still' ? 'reduce' : 'no-preference' });
  await c.addInitScript((p) => { Object.defineProperty(navigator, 'platform', { get: () => p }); Object.defineProperty(navigator, 'userAgentData', { get: () => undefined }); }, platform);
  const page = await c.newPage(), wrong = [], loads = []; page.on('pageerror', (e) => wrong.push(e.message)); page.on('console', (m) => m.type() === 'error' && wrong.push(m.text())); page.on('download', (d) => loads.push(d.url())); const away = []; page.on('request', (r) => { if (!r.url().startsWith(base) && !/^(blob|data):/.test(r.url())) away.push(r.url()); });
  await page.goto(base, { waitUntil: 'load' });
  if (who !== 'still') ok(await page.waitForFunction(() => document.documentElement.classList.contains('live') || !document.createElement('canvas').getContext('webgl2'), null, { timeout: 25000 }).then(() => true, () => false), who + ': the 3D instrument starts');
  ok(await page.locator('.hero [data-pc]').isVisible(), who + ': Windows download is on the first screen');
  ok(await page.locator('.hero .other').isVisible() === (who === 'mac'), who + ': only Mac visitors get the link to the Mac site');
  if (out) await page.screenshot({ path: `${out}/${who}-0.png` });
  for (const id of ['gpu', 'cpu', 'fans', 'local-ai', 'hand-back', 'full-speed', 'demo', 'cooling', 'shots-h', 'download', 'faq']) {
    await page.evaluate((i) => { const e = document.getElementById(i), live = document.documentElement.classList.contains('live') && e.matches('.ch'); scrollTo({ top: e.getBoundingClientRect().top + scrollY + (live ? e.offsetHeight * (i === 'hand-back' ? 0.99 : 0.5) - innerHeight / 2 : -20), behavior: 'instant' }); }, id);
    await page.waitForTimeout(who === 'still' ? 250 : 1500); if (out) await page.screenshot({ path: `${out}/${who}-${id}.png` });
    ok(!(await page.evaluate(() => document.documentElement.scrollWidth > innerWidth + 1)), `${who}: nothing sticks out sideways at ${id}`);
  }
  await page.locator('.find-pick button').first().scrollIntoViewIfNeeded(); for (const b of await page.locator('.find-pick button').all()) { await b.click(); const k = await b.getAttribute('data-find'); ok(await page.locator('.find-group:visible').count() === 1 && await page.locator(`[data-group=${k}] li:visible`).count() > 1, `${who}: ${k} shows its own options`); if (out && k !== 'board') await page.locator('#cooling').screenshot({ path: `${out}/${who}-find-${k}.png` }); }
  // The film: nothing before the click, then only the version that fits the window, with sound and controls.
  { const films = []; page.on('request', (r) => r.url().endsWith('.mp4') && films.push(r.url().split('/').pop())); const idle = await page.evaluate(() => { const v = document.querySelector('#fs-player'); return v.paused && !v.autoplay && v.preload === 'none' && v.readyState === 0; });
    await page.locator('#fs-film .reel-play').click(); const plays = await page.waitForFunction(() => document.querySelector('#fs-player').currentTime > 0.3, null, { timeout: 15000 }).then(() => true, () => false); const v = await page.evaluate(() => { const f = document.querySelector('#fs-player'), r = { w: f.videoWidth, on: f.controls && !f.muted }; f.pause(); return r; });
    ok(idle && plays && v.on && v.w === (who === 'phone' ? 1080 : 1920) && new Set(films).size === 1 && films[0] === `gaming-windows-${who === 'phone' ? '9x16' : '16x9'}.mp4`, who + ': the film waits for the click and loads one version', films.join() + JSON.stringify(v)); }
  for (const q of await page.locator('.faq summary').all()) { await q.click(); } ok(await page.locator('.faq details[open] p').count() === await page.locator('.faq details').count(), who + ': every question opens');
  ok(await page.evaluate(() => [...document.images].filter((i) => i.currentSrc && i.complete && !i.naturalWidth).length) === 0, who + ': no broken picture');
  ok(wrong.length === 0, who + ': no error in the browser', wrong.join(' | ')); ok(loads.length === 0, who + ': nothing downloads by itself'); ok(away.length === 0, who + ': no request leaves the site', away.join(' ')); await c.close();
}));

// ---- the downloads
if (process.env.LINKS) for (const u of new Set([...html.matchAll(/href="(https:[^"]+)"/g)].map((m) => m[1]))) { const r = await fetch(u, { method: 'HEAD' }).catch((e) => ({ status: e.message })); ok(r.status === 200, 'link works: ' + u, r.status); }
await browser.close(); server.close(); console.log(`${passed} passed, ${failed} failed`); process.exit(failed ? 1 : 0);
