// The Windows website in a real browser. Needs Node and Playwright: WEB_TOOLS=<folder with node_modules> node tests/site.mjs [pictures folder] [address]
// Uses the installed Chrome. BROWSER=webkit uses Playwright's own WebKit instead, or the one at BROWSER_PATH.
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
const version = JSON.parse(await readFile(root + 'release.json', 'utf8')).version;      // the release on offer. Common.props may already build the next one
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
const people = [['windows', 1440, 900, ua('Windows NT 10.0; Win64; x64'), 'Win32'], ['laptop', 1280, 640, ua('Windows NT 10.0; Win64; x64'), 'Win32'], ['mac', 1280, 800, ua('Macintosh; Intel Mac OS X 10_15_7'), 'MacIntel'], ['phone', 390, 800, ua('Linux; Android 15; Pixel 9'), 'Linux armv81'], ['still', 1280, 800, ua('Windows NT 10.0; Win64; x64'), 'Win32'],
  ['tablet', 820, 1180, ua('Windows NT 10.0; Win64; x64'), 'Win32', 'light'], ['small', 320, 640, ua('Linux; Android 15; Pixel 9'), 'Linux armv81', 'light'], ['wide', 2560, 1080, ua('Windows NT 10.0; Win64; x64'), 'Win32', 'light']];
// The timed limit to try: half for 15 minutes, then Release and Forget, by mouse and by keyboard. Nothing on the page may move when a button is pressed.
async function budget(page, who) {
  const b = (name) => page.locator(`#budget [data-b=${name}]`), read = async (...n) => Promise.all(n.map((x) => b(x).textContent()));
  const press = async (name) => { await b(name).focus(); await page.keyboard.press(name === 'keep' ? 'Space' : 'Enter'); }, places = () => page.evaluate(() => [...document.querySelectorAll('#budget .bench, #budget .bench-view > *, #budget .app-card, #budget .bench-time, #budget button, #release-forget')].map((e) => Math.round(e.getBoundingClientRect().top + scrollY)).join());
  // At the start both captions can be read in full: no line of them crosses the divider.
  { const over = await page.evaluate(() => { const box = document.querySelector('.split-in').getBoundingClientRect(), mid = box.left + box.width / 2, out = []; for (const [q, side] of [['.side-before p', 1], ['.side-after p', -1]]) for (const e of document.querySelectorAll(q + ' > *')) { const r = document.createRange(); r.selectNodeContents(e); for (const l of r.getClientRects()) { const past = side > 0 ? l.right - (mid - 14) : mid + 14 - l.left; if (past > 0) out.push(e.textContent + ' ' + Math.round(past)); } } return out; }); ok(over.length === 0, who + ': no caption crosses the divider', over.join(' | ')); }
  await b('limit').scrollIntoViewIfNeeded(); const before = await places(); let still = true; const same = async () => { still &&= await places() === before; };
  ok((await read('uses', 'now', 'later')).join() === '88%,No limit,No limit', who + ': the sample starts without a limit'); await b('limit').click(); await same();
  ok((await read('uses', 'card', 'now')).join('|') === '50%|15 min left. On. At most 50%.|At most 50%', who + ': half for 15 minutes', (await read('uses', 'card', 'now')).join('|'));
  await press('keep'); await same(); await press('wait'); await press('wait'); await same(); ok((await read('card'))[0].startsWith('5 min left.') && await b('forget').isVisible(), who + ': time passes, and a saved rule can be forgotten');
  if (out) await page.locator('.bench').screenshot({ path: `${out}/${who}-bench.png` });
  await press('wait'); await same(); ok(await page.locator('#budget .toast').isVisible() && (await read('said'))[0].startsWith('The time is over: the 50% CPU limit is off. The saved rule stays'), who + ': the end comes with the app’s message');
  // Seen from the button that lets time pass, at the lower edge of the window: the graph's end and the app's message are in view, below the header.
  { await page.evaluate(() => { const r = document.querySelector('[data-b=wait]').getBoundingClientRect(); scrollBy({ top: r.bottom - innerHeight + 16, behavior: 'instant' }); }); const t = await page.evaluate(() => { const r = document.querySelector('#budget .toast').getBoundingClientRect(); return [r.top, r.bottom, innerHeight].map(Math.round); }); ok(t[0] >= 62 && t[1] <= t[2], who + ': the message is in view beside the button', t.join()); }
  await press('back'); await press('release'); await same(); ok((await read('now', 'later')).join() === 'No limit,At most 50%', who + ': Release ends it now, and it waits for the next time');
  await press('open'); await same(); await press('open'); await same(); ok((await read('now', 'now2', 'card')).join('|') === 'At most 50%|until it closes|On. At most 50%.', who + ': opened again, the saved limit is back');
  await press('forget'); await same(); ok((await read('now', 'later', 'said')).join('|') === 'No limit|No limit|The rule is deleted.' && await page.evaluate(() => document.activeElement.dataset.b) === 'limit', who + ': Forget deletes the rule, and the keyboard keeps a place');
  await press('open'); await press('open'); ok((await read('now'))[0] === 'No limit', who + ': opened again after Forget, no limit'); await press('release'); ok((await read('now'))[0] === 'No limit', who + ': a greyed out button does nothing');
  // The same without a saved rule, the first thing most visitors try.
  await press('over'); await press('limit'); await same(); for (let i = 0; i < 3; i++) { await press('wait'); await same(); } ok(/nothing is saved/.test((await read('hint'))[0]) && still, who + ': a limit that was not saved ends, and nothing moves', still); await press('over');
  // The next step follows what is chosen, and the spoken value of the divider doesn't sound like a processor figure.
  await b('share').fill('20'); await page.locator('#budget [data-minutes="0"]').click(); ok((await read('hint'))[0] === 'Set to 20% while it runs. Press Limit CPU.', who + ': the next step names what is chosen', (await read('hint'))[0]);
  await press('over'); await same(); ok((await read('uses', 'later')).join() === '88%,No limit' && still, who + ': starts over, and nothing moved on the way', still);
  // The divider: arrow keys, a drag, and a finger.
  const bar = page.locator('.split input'), at = () => page.evaluate(() => [+document.querySelector('.split input').value, document.querySelector('.split').style.getPropertyValue('--at')]); await bar.scrollIntoViewIfNeeded(); await page.evaluate(() => { const r = document.querySelector('.split').getBoundingClientRect(); scrollBy({ top: r.top - 90, behavior: 'instant' }); }); await bar.focus();
  await page.keyboard.press('ArrowRight'); const right = await at(); await page.keyboard.press('ArrowLeft'); await page.keyboard.press('ArrowLeft'); const leftKey = await at(); await page.keyboard.press('Home'); const home = await at(); await page.keyboard.press('End'); const end = await at(); ok(right.join() === '55,55%' && leftKey.join() === '45,45%' && home[0] === 0 && end[1] === '100%', who + ': arrow keys, Home and End move the divider', [right, leftKey, home, end].join(' / '));
  { const said = await bar.getAttribute('aria-valuetext'); ok(/^Divider at 100%\. .*up to 88%/.test(said), who + ': the divider says what is shown', said); }
  const r = await page.locator('.split-in').boundingBox(), y = r.y + r.height / 2; await page.mouse.move(r.x + r.width - 2, y); await page.mouse.down(); await page.mouse.move(r.x + r.width * 0.6, y, { steps: 5 }); await page.mouse.move(r.x + r.width * 0.3, y, { steps: 5 }); await page.mouse.up(); const drag = await at(); ok(Math.abs(drag[0] - 30) < 2 && drag[1] === drag[0] + '%', who + ': the divider follows a drag', drag.join());
  if (engine === 'chrome') { const cdp = await page.context().newCDPSession(page), touch = (type, x) => cdp.send('Input.dispatchTouchEvent', { type, touchPoints: x == null ? [] : [{ x, y }] }); const top = await page.evaluate(() => scrollY); await touch('touchStart', r.x + r.width * 0.3); for (let i = 1; i <= 8; i++) await touch('touchMove', r.x + r.width * (0.3 + i * 0.05)); await touch('touchEnd'); const finger = await at(); ok(Math.abs(finger[0] - 70) < 3 && Math.abs(await page.evaluate(() => scrollY) - top) < 2, who + ': and a finger, without scrolling the page', finger.join()); await cdp.detach(); }
  if (out) await page.locator('#budget').screenshot({ path: `${out}/${who}-budget-all.png` });
}
// Words that are too faint for their ground, worked out from the colours of the page. Words over pictures are left out: they are looked at.
const faint = (page) => page.evaluate(() => {
  const paint = document.createElement('canvas').getContext('2d', { willReadFrequently: true }), rgba = (c) => { paint.clearRect(0, 0, 1, 1); paint.fillStyle = c; paint.fillRect(0, 0, 1, 1); const d = paint.getImageData(0, 0, 1, 1).data; return [d[0], d[1], d[2], d[3] / 255]; };
  const over = (a, b) => [0, 1, 2].map((i) => a[i] * a[3] + b[i] * (1 - a[3])), lum = (c) => { const [r, g, b] = c.map((v) => ((v /= 255) <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4)); return 0.2126 * r + 0.7152 * g + 0.0722 * b; };
  const out = new Set(); for (const e of document.querySelectorAll('.budget *, .how *, .find *, .shots *, .download-pc *, .faq *, .pc-foot *, .guide *')) {
    if (![...e.childNodes].some((n) => n.nodeType === 3 && n.data.trim()) || !e.checkVisibility({ visibilityProperty: true }) || e.closest('.split-in, .sr, svg, [aria-disabled=true]')) continue;
    const layers = []; for (let p = e; p; p = p.parentElement) { const own = rgba(getComputedStyle(p).backgroundColor), behind = rgba(getComputedStyle(p, '::before').backgroundColor); if (p.matches('.btn') && behind[3]) layers.push(behind); if (own[3]) layers.push(own); if (own[3] === 1) break; }
    let ground = [13, 14, 14]; for (const l of layers.reverse()) ground = over(l, ground); const st = getComputedStyle(e), ink = over(rgba(st.color), ground), [a, b] = [lum(ink), lum(ground)].sort((x, y) => y - x), ratio = (a + 0.05) / (b + 0.05), size = parseFloat(st.fontSize);
    if (ratio < (size >= 24 || (size >= 18.7 && +st.fontWeight >= 700) ? 3 : 4.5)) out.add(`${e.textContent.trim().slice(0, 24)} ${ratio.toFixed(1)}`);
  } return [...out]; });
const browser = engine === 'chrome' ? await playwright.chromium.launch({ channel: 'chrome' }) : await playwright[engine].launch({ executablePath: process.env.BROWSER_PATH });
// Every link and button that stands on its own is at least 44 px high and wide. Links inside a sentence keep the line.
const small = (page) => page.evaluate(() => [...document.querySelectorAll('a[href], button, summary')].filter((e) => !e.matches('.ch .body a, .speed .hint a, .tested a, .faq details p a, .guide > p:not(.guide-next) a') && e.checkVisibility({ visibilityProperty: true }) && e.getClientRects().length)
  .map((e) => [e, e.getBoundingClientRect()]).filter(([, r]) => r.height < 43.5 || r.width < 43.5).map(([e, r]) => `${(e.textContent.trim() || e.getAttribute('aria-label') || e.className).slice(0, 24)} ${Math.round(r.width)}x${Math.round(r.height)}`));
// And no two of them lie on top of each other.
const piled = (page) => page.evaluate(() => { const all = [...document.querySelectorAll('a[href]:not(.skip), button, summary')].filter((e) => e.checkVisibility({ visibilityProperty: true }) && e.getClientRects().length && !e.closest('.site-head, .stage, .reel')), hit = [];
  all.forEach((a, i) => { const p = a.getBoundingClientRect(); for (const b of all.slice(i + 1)) { const q = b.getBoundingClientRect(); if (Math.min(p.right, q.right) - Math.max(p.left, q.left) > 1 && Math.min(p.bottom, q.bottom) - Math.max(p.top, q.top) > 1) hit.push(a.textContent.trim().slice(0, 20) + ' / ' + b.textContent.trim().slice(0, 20)); } }); return hit; });
await Promise.all(people.map(async ([who, width, height, userAgent, platform, colorScheme = 'dark']) => {
  const c = await browser.newContext({ viewport: { width, height }, userAgent, colorScheme, reducedMotion: who === 'still' ? 'reduce' : 'no-preference' });
  await c.addInitScript((p) => { Object.defineProperty(navigator, 'platform', { get: () => p }); Object.defineProperty(navigator, 'userAgentData', { get: () => undefined }); }, platform);
  // The test never writes to the clipboard of the computer it runs on.
  await c.addInitScript(() => Object.defineProperty(navigator, 'clipboard', { get: () => ({ writeText: async (t) => { window.copied = t; } }) }));
  await c.addInitScript(() => { window.moved = 0; try { new PerformanceObserver((l) => { for (const e of l.getEntries()) if (!e.hadRecentInput) window.moved += e.value; }).observe({ type: 'layout-shift', buffered: true }); } catch { window.moved = null; } });
  const page = await c.newPage(), wrong = [], loads = []; page.on('pageerror', (e) => wrong.push(e.message)); page.on('console', (m) => m.type() === 'error' && wrong.push(m.text())); page.on('download', (d) => loads.push(d.url())); const away = []; page.on('request', (r) => { if (!r.url().startsWith(base) && !/^(blob|data):/.test(r.url())) away.push(r.url()); });
  await page.goto(base, { waitUntil: 'load' });
  if (who === 'small') ok(await page.evaluate(() => !document.documentElement.classList.contains('live')), who + ': the simple view, without 3D'); else if (who !== 'still') ok(await page.waitForFunction(() => document.documentElement.classList.contains('live') || !document.createElement('canvas').getContext('webgl2'), null, { timeout: 25000 }).then(() => true, () => false), who + ': the 3D instrument starts');
  ok(await page.locator('.hero [data-pc]').isVisible() && await page.locator('.hero [data-pc]').evaluate((e) => e.getBoundingClientRect().bottom <= innerHeight), who + ': Windows download is on the first screen');
  ok(await page.locator('.hero [data-zip]').isVisible() && await page.locator('.hero [data-zip]').evaluate((e) => e.getBoundingClientRect().bottom <= innerHeight), who + ': the portable ZIP is on the first screen too');
  ok(await page.locator('.hero a[href="#budget"]').evaluate((e) => e.checkVisibility() && e.getBoundingClientRect().bottom <= innerHeight), who + ': the timed limit can be reached from the first screen');
  { const tiny = await small(page); ok(tiny.length === 0, who + ': targets on the first screen and below are 44 px', tiny.join(' | ')); }
  if (who === 'still') { const hit = await piled(page); ok(hit.length === 0, who + ': no target lies on another', hit.join(' | ')); }
  // Each copy button says which file it is for, copies that file's sum and takes its name back.
  const sums = (await page.locator('.copy-hash').evaluateAll((all) => all.map((b) => b.dataset.what))).map((w) => (w === 'Installer' ? 'installer' : w)); ok(sums.length >= 2 && new Set(sums).size === sums.length, who + ': a copy button for each file', sums.join());
  for (const [i, what] of sums.entries()) { const b = page.locator('.copy-hash').nth(i), name = `Copy ${what} hash`; const before = await b.textContent(); await b.click();
    const after = [await b.textContent(), await page.locator('#copy-said').textContent(), await page.evaluate(() => window.copied), await page.locator('.checksum code').nth(i).textContent()];
    const back = await page.waitForFunction(([n, label]) => document.querySelectorAll('.copy-hash')[n].textContent === label, [i, name], { timeout: 6000 }).then(() => true, () => false);
    ok(before === name && after[0] === 'Copied' && after[1].toLowerCase() === `${what} hash copied.`.toLowerCase() && after[2] === after[3] && back, `${who}: ${name}`, after.join(' / ')); }
  // The first screen: the app itself, whom it helps, the version, what it needs, how far it is tested, and the way to the Mac page. For everybody, and in the window.
  await page.evaluate(() => scrollTo({ top: 0, behavior: 'instant' })); await page.waitForTimeout(who === 'still' ? 100 : 900); if (out) await page.screenshot({ path: `${out}/${who}-0.png` });
  { const low = await page.evaluate(() => ['.lead', '.facts', '.note', '.other a'].filter((q) => { const r = document.querySelector('.hero ' + q).getBoundingClientRect(); return !(r.top >= 62 && r.bottom - (q === '.other a' ? 20 : 0) <= innerHeight - (innerWidth > 940 ? 48 : 0) && r.left >= 0 && r.right <= innerWidth); })); ok(low.length === 0, who + ': the facts and the Mac link are on the first screen', low.join());
    const seen = await page.evaluate(() => { const s = document.querySelector('.sheet img'), p = document.querySelector('.poster img'), r = (s.checkVisibility() ? s : p).getBoundingClientRect(); return s.checkVisibility() ? innerHeight - r.top : r.height; }); ok(seen >= 60, who + ': the app is in the first picture', Math.round(seen)); }
  { const moved = await page.evaluate(() => window.moved); if (moved != null) ok(moved < 0.02, who + ': nothing moves while the page loads', moved); }
  await budget(page, who);
  for (const id of ['gpu', 'cpu', 'fans', 'local-ai', 'hand-back', 'budget', 'full-speed', 'demo', 'cooling', 'shots-h', 'download', 'uninstall', 'faq']) {
    await page.evaluate((i) => { const e = document.getElementById(i), live = document.documentElement.classList.contains('live') && e.matches('.ch'); scrollTo({ top: e.getBoundingClientRect().top + scrollY + (live ? e.offsetHeight * (i === 'hand-back' ? 0.99 : 0.5) - innerHeight / 2 : -20), behavior: 'instant' }); }, id);
    await page.waitForTimeout(who === 'still' ? 250 : 1500); if (out) await page.screenshot({ path: `${out}/${who}-${id}.png` });
    ok(!(await page.evaluate(() => document.documentElement.scrollWidth > innerWidth + 1)), `${who}: nothing sticks out sideways at ${id}`);
  }
  await page.locator('.find-pick button').first().scrollIntoViewIfNeeded(); for (const b of await page.locator('.find-pick button').all()) { await b.click(); const k = await b.getAttribute('data-find'); ok(await page.locator('.find-group:visible').count() === 1 && await page.locator(`[data-group=${k}] li:visible`).count() > 1, `${who}: ${k} shows its own options`); if (out && k !== 'board') await page.locator('#cooling').screenshot({ path: `${out}/${who}-find-${k}.png` }); }
  // The film: nothing before the click, then only the version that fits the window, with sound and controls.
  { const tall = width <= 700 && height > width, films = []; page.on('request', (r) => r.url().endsWith('.mp4') && films.push(r.url().split('/').pop())); const idle = await page.evaluate(() => { const v = document.querySelector('#fs-player'); return v.paused && !v.autoplay && v.preload === 'none' && v.readyState === 0; });
    await page.locator('#fs-film .reel-play').click(); const plays = await page.waitForFunction(() => document.querySelector('#fs-player').currentTime > 0.3, null, { timeout: 15000 }).then(() => true, () => false); const v = await page.evaluate(() => { const f = document.querySelector('#fs-player'), r = { w: f.videoWidth, on: f.controls && !f.muted }; f.pause(); return r; });
    ok(idle && plays && v.on && v.w === (tall ? 1080 : 1920) && new Set(films).size === 1 && films[0] === `gaming-windows-${tall ? '9x16' : '16x9'}.mp4`, who + ': the film waits for the click and loads one version', films.join() + JSON.stringify(v)); }
  for (const q of await page.locator('.faq summary').all()) { await q.click(); } ok(await page.locator('.faq details[open] p').count() === await page.locator('.faq details').count(), who + ': every question opens');
  ok(await page.evaluate(() => [...document.images].filter((i) => i.currentSrc && i.complete && !i.naturalWidth).length) === 0, who + ': no broken picture');
  { const weak = await faint(page); ok(weak.length === 0, `${who}: every word stands out from its ground, ${colorScheme}`, weak.join(' | ')); }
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
    const weak = await faint(other); ok(weak.length === 0, `${who}: ${address}: every word stands out, ${colorScheme}`, weak.join(' | '));
    if (width <= 940) { await other.locator('.menu summary').click(); ok(await other.locator('.menu nav a:visible').count() === 4, `${who}: ${address} has a menu without scripts`); }
    ok(bad.length === 0, `${who}: ${address} shows no error`, bad.join(' | ')); await other.close();
  }
  ok(wrong.length === 0, who + ': no error in the browser', wrong.join(' | ')); ok(loads.length === 0, who + ': nothing downloads by itself'); ok(away.length === 0, who + ': no request leaves the site', away.join(' ')); await c.close();
}));

// ---- without scripts, and without 3D
{ const c = await browser.newContext({ viewport: { width: 390, height: 800 }, javaScriptEnabled: false }), page = await c.newPage(); await page.goto(base, { waitUntil: 'load' });
  const seen = (q) => page.locator(q).first().isVisible(); ok(await seen('.hero [data-pc]') && await seen('.hero .other a') && await seen('.sheet img') && await seen('.split .side-before') && await seen('.split .side-after') && await seen('.ways') && !await seen('.bench') && !await seen('.split input') && !await seen('.find-pick'), 'without scripts: downloads, both pictures and both outcomes, and no dead control');
  if (out) await page.locator('#budget').screenshot({ path: `${out}/noscript-budget.png` }); await c.close(); }
{ const c = await browser.newContext({ viewport: { width: 844, height: 390 }, colorScheme: 'light' }), page = await c.newPage(); await page.goto(base, { waitUntil: 'load' });
  const low = await page.evaluate(() => ['[data-pc]', '[data-zip]', '.lead', '.facts', '.note', '.other', 'a[href="#budget"]'].filter((q) => { const e = document.querySelector('.hero ' + q); return !e.checkVisibility() || e.getBoundingClientRect().bottom > innerHeight; })); ok(low.length === 0, 'a phone held sideways: the facts and the Mac link are on the first screen', low.join()); if (out) await page.screenshot({ path: `${out}/sideways-0.png` });
  ok(await page.evaluate(() => getComputedStyle(document.querySelector('.budget .kicker')).textShadow) === 'none', 'no dark glow around words on light paper'); await c.close(); }
{ const c = await browser.newContext({ viewport: { width: 1280, height: 800 } }); await c.addInitScript(() => { const get = HTMLCanvasElement.prototype.getContext; HTMLCanvasElement.prototype.getContext = function (k, ...a) { return /webgl/.test(k) ? null : get.call(this, k, ...a); }; });
  const page = await c.newPage(), wrong = []; page.on('pageerror', (e) => wrong.push(e.message)); await page.goto(base, { waitUntil: 'load' }); await page.locator('#budget [data-b=limit]').click();
  ok(await page.evaluate(() => !document.documentElement.classList.contains('live')) && await page.locator('#budget [data-b=uses]').textContent() === '50%' && await page.locator('#gpu .still img').isVisible() && !wrong.length, 'without 3D: still pictures, and the timed limit works', wrong.join()); await c.close(); }

// ---- back from another page: the browser must not put old values under a new sample
{ const c = await browser.newContext({ viewport: { width: 1280, height: 800 } }), page = await c.newPage(), b = (n) => page.locator(`#budget [data-b=${n}]`); await page.goto(base, { waitUntil: 'load' }); await b('share').fill('20'); await b('limit').click(); await b('keep').click(); await page.locator('.split input').fill('20');
  await page.goto(base + 'gaming.html', { waitUntil: 'load' }); await page.goBack({ waitUntil: 'load' }); await b('limit').waitFor(); await page.waitForTimeout(300);
  const got = await page.evaluate(() => { const v = (n) => document.querySelector(`#budget [data-b=${n}]`), bar = document.querySelector('.split input'); return { shown: v('percent').textContent === v('share').value + '%', rule: v('keep').checked === (v('later').textContent !== 'No limit'), split: document.querySelector('.split').style.getPropertyValue('--at') === bar.value + '%' }; }); ok(got.shown && got.rule && got.split, 'after Back the controls and the sample agree', JSON.stringify(got));
  const share = await b('share').inputValue(); if (await b('limit').textContent() === 'Limit CPU') await b('limit').click(); ok((await b('card').textContent()).endsWith(`At most ${share}%.`), 'and Limit CPU sets what the slider shows', share + ' / ' + await b('card').textContent()); await c.close(); }
// ---- the sample fails to load: everything else on the page still works, and nothing asks for a drag that isn't there
{ const c = await browser.newContext({ viewport: { width: 1280, height: 800 } }), page = await c.newPage(); await page.route('**/budget.js', (r) => r.abort()); await page.goto(base, { waitUntil: 'load' }); await page.waitForTimeout(500);
  const seen = await page.evaluate(() => Object.fromEntries(['.copy-hash', '.find-pick', '.reel-play', '.bench', '.split-hint', '.split input', '.ways'].map((q) => { const e = document.querySelector(q); return [q, !!e && e.checkVisibility({ visibilityProperty: true })]; }))), gap = await page.evaluate(() => document.querySelector('.bench')?.getBoundingClientRect().height || 0);
  ok(seen['.copy-hash'] && seen['.find-pick'] && seen['.reel-play'] && seen['.ways'] && !seen['.bench'] && !seen['.split-hint'] && !seen['.split input'] && gap === 0, 'without the sample: the rest of the page works, and no gap is left', JSON.stringify(seen) + gap); await c.close(); }
// ---- more contrast, and the system's own colours: a greyed out button has a sign besides its colour, and the slider has a track. Chrome only: WebKit has no forced colours.
if (engine === 'chrome') for (const [name, look] of [['more', { contrast: 'more' }], ['more-light', { contrast: 'more', colorScheme: 'light' }], ['forced', { forcedColors: 'active' }], ['forced-dark', { forcedColors: 'active', colorScheme: 'dark' }]]) { const c = await browser.newContext({ viewport: { width: 1280, height: 800 }, colorScheme: 'dark', ...look }), page = await c.newPage(); await page.goto(base, { waitUntil: 'load' }); await page.locator('#budget [data-b=limit]').click(); await page.mouse.move(0, 0);
  const sign = await page.evaluate(() => { const of = (n) => { const s = getComputedStyle(document.querySelector(`#budget [data-b=${n}]`)); return [s.borderTopStyle, s.color, s.opacity].join(); }; return { off: of('limit'), on: of('release') }; }); ok(sign.off.startsWith('dashed') && sign.on.startsWith('solid') && sign.off.split(',').slice(1).join() !== sign.on.split(',').slice(1).join(), name + ' contrast: a greyed out button looks different', JSON.stringify(sign));
  const shot = (await page.locator('#b-share').screenshot()).toString('base64'), track = await page.evaluate(async (d) => { const i = new Image(); i.src = 'data:image/png;base64,' + d; await i.decode(); const k = document.createElement('canvas'); k.width = i.width; k.height = i.height; const g = k.getContext('2d'); g.drawImage(i, 0, 0); const at = (y) => [...g.getImageData(Math.round(i.width * 0.85), y, 1, 1).data].slice(0, 3), ground = at(2); return Math.max(...[-2, -1, 0, 1, 2].map((o) => Math.max(...at(Math.round(i.height / 2) + o).map((v, n) => Math.abs(v - ground[n]))))); }, shot); ok(track > 60, name + ' contrast: the slider has a track', track);
  if (out) await page.locator('.bench').screenshot({ path: `${out}/${name}-bench.png` }); if (out) await page.locator('.split').screenshot({ path: `${out}/${name}-split.png` }); await c.close(); }

// ---- the downloads
if (process.env.LINKS) for (const u of new Set([...html.matchAll(/href="(https:[^"]+)"/g)].map((m) => m[1]))) { const r = await fetch(u, { method: 'HEAD' }).catch((e) => ({ status: e.message })); ok(r.status === 200, 'link works: ' + u, r.status); }
await browser.close(); server.close(); console.log(`${passed} passed, ${failed} failed`); process.exit(failed ? 1 : 0);
