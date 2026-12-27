// The website's pages without a browser: links, search basics, and that what the guides and uninstall steps say is what the app and its installer do.
// Usage: node tests/pages.mjs
import { readFile, readdir } from 'node:fs/promises';
let passed = 0, failed = 0;
const ok = (yes, name, got = '') => { if (yes) passed++; else { failed++; console.log('  FAIL', name, got); } };
const at = (p) => new URL('../' + p, import.meta.url), text = (p) => readFile(at(p), 'utf8');
const BASE = 'https://openiteration.github.io/PerfLimiter-Windows/', ROOT = '/PerfLimiter-Windows/';

const names = (await readdir(at('site/'))).filter((f) => f.endsWith('.html')).sort();
const pages = Object.fromEntries(await Promise.all(names.map(async (f) => [f, await text('site/' + f)])));
ok(names.join() === '404.html,gaming.html,index.html,laptop.html', 'the pages of the site', names.join());
const found = names.filter((f) => f !== '404.html'), address = (f) => BASE + (f === 'index.html' ? '' : f);
const sitemap = await text('site/sitemap.xml');
ok(sitemap.startsWith('<?xml') && [...sitemap.matchAll(/<loc>([^<]*)<\/loc>/g)].map((m) => m[1]).sort().join() === found.map(address).sort().join(), 'the sitemap names every page and no other');

const ids = (html) => new Set([...html.matchAll(/\sid="([^"]+)"/g)].map((m) => m[1]));
const meta = (html, key) => html.match(new RegExp(`<meta (?:name|property)="${key}" content="([^"]*)">`))?.[1];
const csp = pages['index.html'].match(/<meta http-equiv="Content-Security-Policy"[^>]*>/)[0];
for (const [f, html] of Object.entries(pages)) {
  ok((html.match(/<title>[^<]+<\/title>/g) || []).length === 1 && meta(html, 'description') && (html.match(/<h1[ >]/g) || []).length === 1, f + ': one title, a description, one main heading');
  ok(html.includes(csp) && !/\sstyle="|\son[a-z]+="|<script(?![^>]*(src=|type="application\/ld\+json"))/.test(html), f + ': the same content policy, and nothing written inline that it would block');
  ok(!/macOS|Apple|menu bar|MacBook|M4 Max|\.dmg/i.test(html), f + ': no Mac wording');
  for (const m of html.matchAll(/\s(?:src|href)="([^"]+)"/g)) {
    const link = m[1]; if (/^(https:|data:)/.test(link)) continue;
    if (link.startsWith('#')) { ok(link.startsWith('#i-') || ids(html).has(link.slice(1)), `${f}: target exists: ${link}`); continue; }
    ok(f === '404.html' ? link.startsWith(ROOT) : link.startsWith('./'), `${f}: this kind of address works there: ${link}`);
    const [path, anchor] = link.replace(ROOT, './').slice(2).split('#'), file = path || 'index.html';
    const there = await readFile(at('site/' + file)).then(() => true, () => false);
    ok(there && (!anchor || ids(pages[file]).has(anchor)), `${f}: link resolves: ${link}`);
  }
  if (f === '404.html') { ok(meta(html, 'robots') === 'noindex' && !html.includes('rel="canonical"'), f + ': not for search engines'); continue; }
  ok(html.includes(`<link rel="canonical" href="${address(f)}">`) && meta(html, 'og:url') === address(f), f + ': canonical and card address are its own');
  ok(['og:type', 'og:site_name', 'og:title', 'og:description', 'og:image:alt', 'twitter:title', 'twitter:description', 'twitter:image:alt'].every((k) => meta(html, k)) && meta(html, 'twitter:card') === 'summary_large_image', f + ': card tags');
  const picture = meta(html, 'og:image'), png = picture?.startsWith(BASE) && await readFile(at('site/' + picture.slice(BASE.length))).catch(() => null);
  ok(png && meta(html, 'twitter:image') === picture && png.readUInt32BE(16) === +meta(html, 'og:image:width') && png.readUInt32BE(20) === +meta(html, 'og:image:height'), f + ': the card picture exists and has the size named');
}

// The cooling list is a sample to browse, and says so above its heading.
ok(/<section class="find wrap" id="cooling"[\s\S]{0,200}<p class="kicker">Example list<\/p><h2 id="cooling-h">/.test(pages['index.html']), 'the cooling list is labelled as an example list');

// One name for each download, and the portable ZIP beside the installer on the first screen.
const files = JSON.parse(await text('site/release.json'));
const hero = pages['index.html'].match(/<div class="hero-copy">[\s\S]*?<\/figure>/)[0];
const get = (kind) => files.files.find((f) => f.kind === kind).url;
ok(hero.includes(`href="${get('installer')}" data-pc>Download Windows installer</a>`) && hero.includes('href="#zips" data-zip>Portable ZIPs</a>'), 'the first screen offers the installer first, then the way to the portable ZIPs');
const offer = pages['index.html'].match(/<section class="download-pc paper"[\s\S]*?<div class="install">/)[0];
ok(offer.includes(`btn-primary btn-lg" href="${get('installer')}"`) && (offer.match(/btn-primary/g) || []).length === 1 && offer.includes(`btn-quiet" href="${get('portable')}">ZIP for Intel and AMD<`) && offer.includes(`btn-quiet" href="${get('portable-arm64')}">ZIP for Windows 11 on Arm<`) && offer.indexOf(get('installer')) < offer.indexOf(get('portable')), 'the installer is the primary button, and each ZIP says whom it is for');
// What was tried on what: three kinds of evidence in columns of their own. No column may borrow from another one.
const tried = pages['index.html'].match(/<div class="compat"[\s\S]*?<\/div>/)[0], lines = [...tried.matchAll(/<tr role="row"><th scope="row"[^>]*>([^<]*)<\/th>(.*)<\/tr>/g)].map((m) => [m[1], ...[...m[2].matchAll(/data-on="([^"]*)">([^<]*)</g)].map((c) => c.slice(1))]);
ok(lines.length >= 9 && lines.every((l) => l.slice(1).map((c) => c[0]).join() === 'Physical PC,Virtual machine,Simulated'), 'the table keeps physical PC, virtual machine and simulated apart');
ok(!files.tests.not_on.includes('physical PCs') || (lines.every((l) => /^Not (tested|supported)$/.test(l[1][1])) && tried.includes('No physical PC was tested so far.')), 'no row claims a physical PC while none was tested');
ok(!files.tests.not_on.includes('Windows 10') || lines.find((l) => l[0].startsWith('Windows 10'))[2][1] === 'Not tested', 'Windows 10 is not called tested');
// The warning of Windows: what it says, what a checksum shows, and never the advice to switch a protection off.
const warn = pages['index.html'].match(/<h3 id="warning">[\s\S]*?<p class="which">/)[0];
ok(warn.includes('The files are not signed.') && warn.includes('Leave your protections on.') && warn.includes('That doesn’t show who built it.') && warn.includes('Please don’t switch a protection off for it.') && !/(turn|switch) (off|SmartScreen)|disable/i.test(warn), 'the page says the files are unsigned, and asks nobody to switch a protection off');
ok([...pages['index.html'].matchAll(/ data-pc>([^<]*)</g)].every((m) => m[1] === 'Download Windows installer'), 'the installer buttons have one name');
ok(/class="other">Free and open source\. <a href="https:\/\/openiteration\.github\.io\/PerfLimiter\/\?platform=mac">Looking for Mac\?<\/a>/.test(hero), 'everybody finds the way to the Mac download, without a script');

// The first screen names the version, the Windows it needs and the honest state, as in the record of the release. It never says more than was tested.
ok(hero.includes(`Version ${files.version} · ${files.architecture} · ${files.platform}</p>`), 'the first screen has the version, the Windows it needs and the kind of processor');
ok(!files.signed && files.tests.not_on.includes('physical PCs') && hero.includes('Unsigned preview, tested on virtual machines only.'), 'the first screen says unsigned preview, tested on virtual machines only');
ok(/class="lead">For gamers, creators and anyone with long jobs\./.test(hero), 'the first screen says whom it helps');

// Structured data says what the release says, and invents nothing.
const release = JSON.parse(await text('site/release.json'));
const data = JSON.parse(pages['index.html'].match(/<script type="application\/ld\+json">([\s\S]*?)<\/script>/)[1]);
ok(data['@type'] === 'SoftwareApplication' && data.url === BASE && data.softwareVersion === release.version && data.operatingSystem === release.platform && data.processorRequirements === release.architecture, 'structured data: this app, this release');
ok(data.downloadUrl === release.files.find((f) => f.kind === 'installer').url && data.offers.price === '0', 'structured data: the tested installer, free of charge');
ok(!('aggregateRating' in data) && !('review' in data), 'structured data: no ratings nobody gave');
for (const f of ['gaming.html', 'laptop.html']) ok(!/\d+\.\d+\.\d+/.test(pages[f]), f + ': names no version that would go out of date');

// The words in bold in the guides and the uninstall steps are words a person finds in the app (or in Windows and on the home page).
const app = (await Promise.all(['src/Engine.cs', 'src/Ui/MainWindow.cs', 'src/Ui/OverviewPage.cs', 'src/Ui/Panel.cs', 'src/Ui/Shell.cs'].map(text))).join('\n');
const elsewhere = new Set(['Apps &amp; features', 'Installed apps', 'PerfLimiter', 'Uninstall', 'Laptop']);
const removal = pages['index.html'].match(/<h3 id="uninstall">[\s\S]*?<\/div>/)[0];
for (const [f, part] of [['gaming.html', pages['gaming.html']], ['laptop.html', pages['laptop.html']], ['uninstall steps', removal]])
  for (const m of part.matchAll(/<strong>([^<]+)<\/strong>/g)) ok(elsewhere.has(m[1]) || app.includes(`"${m[1]}"`), `${f}: the app has “${m[1]}”`);

// The samples in the tour are labelled, and use the app's own words.
const part = (id, next) => pages['index.html'].slice(pages['index.html'].indexOf(`<section class="ch${id === 'hand-back' ? ' ch-back' : ''}" id="${id}"`), pages['index.html'].indexOf(next));
const gpu = part('gpu', '<section class="ch" id="cpu"'), restore = part('hand-back', '<div class="desk-leg');
ok(/>Sample: a PC with two graphics adapters</.test(gpu) && gpu.includes('<dt>Integrated graphics</dt>') && gpu.includes('<dt>Graphics</dt>') && app.includes('g.Integrated ? "Integrated graphics" : "Graphics"'), 'GPU chapter: a labelled sample with two adapters, named as the app names them');
const paused = 'limit applies again when the app is closed and opened, or when you choose Limit CPU.';
ok(/>Sample: a saved rule, paused</.test(restore) && restore.includes(`Released. Your saved 10% ${paused}`) && app.includes(`Released. Your saved {r.Percent}% ${paused}`), 'Restore chapter: a labelled paused rule, in the app’s words');

// The 15 minutes on the first screen: the app offers them, and its checks end a timed limit.
const checks = await text('tests/Checks.cs');
ok(/class="lead">[^<]*background app for 15 minutes/.test(pages['index.html']), 'the first screen names the 15-minute limit');
ok(app.includes('("15 minutes", false, () => minutes = 15)') && checks.includes('a limit for some minutes has an end') && checks.includes('and ends by itself, with a message'), 'the app offers 15 minutes and its checks end a timed limit');
ok(/Id = "gaming"[^\n]*PluggedInOnly = true/.test(app) && /Id = "ai"[^\n]*Awake = true, PluggedInOnly = true/.test(app) && /Id = "saver"[^\n]*CpuMax = 60, Boost = 0/.test(app) && !/Id = "(quiet|saver)"[^\n]*PluggedInOnly/.test(app), 'the profiles are as the guides describe them');

// The uninstall steps against the installer and the ZIP.
const iss = await text('installer/PerfLimiter.iss'), build = await text('check.ps1');
ok(/\[UninstallRun\][\s\S]*--quit/.test(iss) && iss.includes('uninsdeletevalue') && /\[UninstallDelete\]\s*(?:Type: [^\n]*\n\s*)*?Type: filesandordirs; Name: "\{localappdata\}\\PerfLimiter"/.test(iss) && iss.includes('{userprograms}\\PerfLimiter'), 'the installer does what the steps say it does');
ok(/Compress-Archive -Path [^\n]*, LICENSE, README\.md/.test(build) && ['PerfLimiter.exe', 'LICENSE', 'README.md'].every((n) => removal.includes(`<code>${n}</code>`)), 'the ZIP steps name the files that are in the ZIP');
ok(app.includes('free.IsEnabled = e.Changed') && removal.includes('isn’t greyed out') && removal.includes('<strong>Everything is back to normal.</strong>'), 'the ZIP steps wait for the app’s own message, and allow for a greyed out button');
ok(removal.includes('<code>%LOCALAPPDATA%\\PerfLimiter</code>') && (await text('src/Data.cs')).includes('SpecialFolder.LocalApplicationData), "PerfLimiter")'), 'the settings folder is the one the app uses');

const copies = [...pages['index.html'].matchAll(/class="copy-hash"[^>]*>([^<]+)</g)].map((m) => m[1]);
ok(copies.length === files.files.length && new Set(copies).size === copies.length, 'one copy button for each file, each with its own name', copies.join(' / '));

console.log(`pages: ${passed} checks passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
