// The Windows website in a real browser. Needs Node and Playwright: WEB_TOOLS=<folder with node_modules> node tests/site.mjs [pictures folder] [address]
// Uses the installed Chrome. BROWSER=webkit uses Playwright's own WebKit instead.
import { createServer } from 'node:http';
import { createRequire } from 'node:module';
import { readFile, readdir } from 'node:fs/promises';
import { extname, join, normalize } from 'node:path';
import { fileURLToPath } from 'node:url';
const playwright = createRequire(join(process.env.WEB_TOOLS || process.cwd(), 'x.js'))('playwright'), engine = process.env.BROWSER || 'chrome';
const root = fileURLToPath(new URL('../site/', import.meta.url)), out = process.argv[2], live = process.argv[3];
let passed = 0, failed = 0;
const ok = (yes, name, got = '') => { if (yes) passed++; else failed++; if (!yes || process.env.ALL) console.log(yes ? 'ok   ' : 'FAIL ', name, got); };

const kinds = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.css': 'text/css', '.svg': 'image/svg+xml', '.png': 'image/png', '.webp': 'image/webp', '.avif': 'image/avif', '.mp4': 'video/mp4', '.vtt': 'text/vtt' };
// Served the way GitHub Pages does it: also under the project's name, a 404 page for what is missing, and parts of a file for films.
const server = createServer(async (q, r) => {
  const p = normalize(decodeURIComponent(new URL(q.url, 'http://x').pathname)).replace(/^\/PerfLimiter-Windows\//, '/'); const f = join(root, p.endsWith('/') ? p + 'index.html' : p);
  let body, type = kinds[extname(f)] || 'application/octet-stream';
  try { body = await readFile(f); } catch { r.writeHead(404, { 'content-type': kinds['.html'] }).end(await readFile(join(root, '404.html')).catch(() => '')); return; }
  const part = /^bytes=(\d+)-(\d*)$/.exec(q.headers.range || '');
  if (!part) { r.writeHead(200, { 'content-type': type, 'content-length': body.length, 'accept-ranges': 'bytes' }).end(body); return; }
  const from = +part[1], to = Math.min(part[2] ? +part[2] : body.length - 1, body.length - 1);
  r.writeHead(206, { 'content-type': type, 'content-length': to - from + 1, 'content-range': `bytes ${from}-${to}/${body.length}`, 'accept-ranges': 'bytes' }).end(body.subarray(from, to + 1));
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
const browser = engine === 'chrome' ? await playwright.chromium.launch({ channel: 'chrome' }) : await playwright[engine].launch();
// Every link and button that stands on its own is at least 44 px high and wide. Links inside a sentence keep the line.
const small = (page) => page.evaluate(() => [...document.querySelectorAll('a[href], button, summary')].filter((e) => !e.matches('.ch .body a, .speed .hint a, .tested a, .faq details p a, .guide > p:not(.guide-next) a') && e.checkVisibility({ visibilityProperty: true }) && e.getClientRects().length)
  .map((e) => [e, e.getBoundingClientRect()]).filter(([, r]) => r.height < 43.5 || r.width < 43.5).map(([e, r]) => `${(e.textContent.trim() || e.getAttribute('aria-label') || e.className).slice(0, 24)} ${Math.round(r.width)}x${Math.round(r.height)}`));
// And no two of them lie on top of each other.
const piled = (page) => page.evaluate(() => { const all = [...document.querySelectorAll('a[href]:not(.skip), button, summary')].filter((e) => e.checkVisibility({ visibilityProperty: true }) && e.getClientRects().length && !e.closest('.site-head, .stage, .reel')), hit = [];
  all.forEach((a, i) => { const p = a.getBoundingClientRect(); for (const b of all.slice(i + 1)) { const q = b.getBoundingClientRect(); if (Math.min(p.right, q.right) - Math.max(p.left, q.left) > 1 && Math.min(p.bottom, q.bottom) - Math.max(p.top, q.top) > 1) hit.push(a.textContent.trim().slice(0, 20) + ' / ' + b.textContent.trim().slice(0, 20)); } }); return hit; });
await Promise.all(people.map(async ([who, width, height, userAgent, platform]) => {
  const c = await browser.newContext({ viewport: { width, height }, userAgent, reducedMotion: who === 'still' ? 'reduce' : 'no-preference' });
  await c.addInitScript((p) => { Object.defineProperty(navigator, 'platform', { get: () => p }); Object.defineProperty(navigator, 'userAgentData', { get: () => undefined }); }, platform);
  // The test never writes to the clipboard of the computer it runs on.
  await c.addInitScript(() => Object.defineProperty(navigator, 'clipboard', { get: () => ({ writeText: async (t) => { window.copied = t; } }) }));
  const page = await c.newPage(), wrong = [], loads = []; page.on('pageerror', (e) => wrong.push(e.message)); page.on('console', (m) => m.type() === 'error' && wrong.push(m.text())); page.on('download', (d) => loads.push(d.url())); const away = []; page.on('request', (r) => { if (!r.url().startsWith(base) && !/^(blob|data):/.test(r.url())) away.push(r.url()); });
  await page.goto(base, { waitUntil: 'load' });
  if (who !== 'still') ok(await page.waitForFunction(() => document.documentElement.classList.contains('live') || !document.createElement('canvas').getContext('webgl2'), null, { timeout: 25000 }).then(() => true, () => false), who + ': the 3D instrument starts');
  ok(await page.locator('.hero [data-pc]').isVisible() && await page.locator('.hero [data-pc]').evaluate((e) => e.getBoundingClientRect().bottom <= innerHeight), who + ': Windows download is on the first screen');
  ok(await page.locator('.hero [data-zip]').isVisible() && await page.locator('.hero [data-zip]').evaluate((e) => e.getBoundingClientRect().bottom <= innerHeight), who + ': the portable ZIP is on the first screen too');
  { const tiny = await small(page); ok(tiny.length === 0, who + ': targets on the first screen and below are 44 px', tiny.join(' | ')); }
  if (who === 'still') { const hit = await piled(page); ok(hit.length === 0, who + ': no target lies on another', hit.join(' | ')); }
  // Each copy button says which file it is for, copies that file's sum and takes its name back.
  for (const [i, what] of [['0', 'installer'], ['1', 'ZIP']]) { const b = page.locator('.copy-hash').nth(+i), name = `Copy ${what} hash`; const before = await b.textContent(); await b.click();
    const after = [await b.textContent(), await page.locator('#copy-said').textContent(), await page.evaluate(() => window.copied), await page.locator('.checksum code').nth(+i).textContent()];
    const back = await page.waitForFunction(([n, label]) => document.querySelectorAll('.copy-hash')[n].textContent === label, [+i, name], { timeout: 6000 }).then(() => true, () => false);
    ok(before === name && after[0] === 'Copied' && after[1].toLowerCase() === `${what} hash copied.`.toLowerCase() && after[2] === after[3] && back, `${who}: ${name}`, after.join(' / ')); }
  ok(await page.locator('.hero .other').isVisible() === (who === 'mac'), who + ': only Mac visitors get the link to the Mac site');
  if (out) await page.screenshot({ path: `${out}/${who}-0.png` });
  for (const id of ['gpu', 'cpu', 'fans', 'local-ai', 'hand-back', 'full-speed', 'demo', 'cooling', 'shots-h', 'download', 'uninstall', 'faq']) {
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
  // The menu and the chapter list, opened.
  await page.evaluate(() => scrollTo({ top: 0, behavior: 'instant' }));
  if (width <= 940) { await page.locator('.menu summary').click(); await page.waitForTimeout(400); const tiny = await small(page); ok(tiny.length === 0, who + ': targets in the open menu are 44 px', tiny.join(' | ')); await page.keyboard.press('Escape'); }
  await page.locator('[data-index]').first().dispatchEvent('click'); await page.waitForTimeout(600);
  { const open = await page.locator('#index[open]').count(), tiny = await small(page); ok(open === 1 && tiny.length === 0, who + ': targets in the open chapter list are 44 px', tiny.join(' | ')); await page.keyboard.press('Escape'); }
  // The guides and the page for a missing address, at the same size.
  for (const [address, heading, status] of [['gaming.html', 'Limit the job behind the game.', 200], ['laptop.html', 'Start with your maker’s tool.', 200], ['PerfLimiter-Windows/no/such/page', 'This page isn’t here.', 404]]) {
    const other = await c.newPage(), bad = []; other.on('pageerror', (e) => bad.push(e.message)); other.on('console', (m) => m.type() === 'error' && !(status === 404 && m.text().includes('404')) && bad.push(m.text()));
    const answer = await other.goto(base + address, { waitUntil: 'load' });
    ok((live || answer.status() === status) && await other.locator('h1').textContent() === heading, `${who}: ${address} is there`, answer.status());
    ok(await other.evaluate(() => document.styleSheets.length === 2 && [...document.styleSheets].every((s) => s.cssRules.length > 10) && document.documentElement.scrollWidth <= innerWidth + 1), `${who}: ${address} has its styles and nothing sticks out sideways`);
    if (out) await other.screenshot({ path: `${out}/${who}-page-${address.split('/').pop()}.png`, fullPage: true });
    const tiny = await small(other), hit = await piled(other); ok(tiny.length === 0 && hit.length === 0, `${who}: ${address} has targets of 44 px, none on another`, [...tiny, ...hit].join(' | '));
    if (width <= 940) { await other.locator('.menu summary').click(); ok(await other.locator('.menu nav a:visible').count() === 4, `${who}: ${address} has a menu without scripts`); }
    ok(bad.length === 0, `${who}: ${address} shows no error`, bad.join(' | ')); await other.close();
  }
  ok(wrong.length === 0, who + ': no error in the browser', wrong.join(' | ')); ok(loads.length === 0, who + ': nothing downloads by itself'); ok(away.length === 0, who + ': no request leaves the site', away.join(' ')); await c.close();
}));

// ---- the downloads
if (process.env.LINKS) for (const u of new Set([...html.matchAll(/href="(https:[^"]+)"/g)].map((m) => m[1]))) { const r = await fetch(u, { method: 'HEAD' }).catch((e) => ({ status: e.message })); ok(r.status === 200, 'link works: ' + u, r.status); }
await browser.close(); server.close(); console.log(`${passed} passed, ${failed} failed`); process.exit(failed ? 1 : 0);
