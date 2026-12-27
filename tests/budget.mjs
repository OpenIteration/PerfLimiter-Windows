// The timed limit on the website, without a browser: does the simulation do what the app does, in the app's words, and is it labelled?
// Usage: node tests/budget.mjs
import { readFile } from 'node:fs/promises';
import { SAMPLE, LONGEST, fresh, acts, isOn, use, next, left, time, card, kept, now, later, hint, trace, half } from '../site/assets/js/budget.js';
let passed = 0, failed = 0;
const ok = (yes, name, got = '') => { if (yes) passed++; else { failed++; console.log('  FAIL', name, got); } };
const text = (p) => readFile(new URL('../' + p, import.meta.url), 'utf8');
const [engine, main, html, checks] = await Promise.all(['src/Engine.cs', 'src/Ui/MainWindow.cs', 'site/index.html', 'tests/Checks.cs'].map(text));
const wait = (s, n) => { for (; n > 0; n--) s = acts.wait(s); return s; };

// ---- 15 minutes
let s = acts.limit(fresh(), 50, 15);
ok(isOn(s) && use(s) === 50 && card(s) === '15 min left. On. At most 50%.', 'half for 15 minutes is on', card(s));
ok(isOn(wait(s, 2)) && card(wait(s, 2)).startsWith('5 min left.'), 'after 10 minutes 5 are left');
let over = wait(s, 3); ok(!isOn(over) && use(over) === SAMPLE.needs && over.percent === 0 && next(over) === 0 && over.said === 'The time is over: the 50% CPU limit is off.', 'after 15 it ends by itself, with the app’s message, and nothing is saved', over.said);
over = wait(acts.keep(s, true), 3); ok(!isOn(over) && over.paused && next(over) === 50 && over.said.endsWith(' The saved rule stays and applies when the app is opened again.'), 'with a saved rule the time also ends, and the rule stays');
const partly = acts.wait(acts.limit(fresh(), 50, 7), 10); ok(partly.at === 15 && partly.line.at(-1).from === 12 && partly.line.at(-1).use === 88, 'an end between two steps comes at its own minute');

// ---- Release and Forget: the running app, and the next time it opens
const saved = acts.keep(s, true), released = acts.release(saved), forgotten = acts.forget(saved);
ok(use(released) === 88 && use(forgotten) === 88 && released.open && forgotten.open, 'both end the limit now, and the app keeps running');
ok(card(released) === 'Released. Your saved 50% limit applies again when the app is closed and opened, or when you choose Limit CPU.' && next(released) === 50 && next(forgotten) === 0, 'Release keeps the rule, Forget deletes it');
ok(forgotten.said === 'The rule is deleted.' && !forgotten.keep && forgotten.percent === 0, 'Forget says so');
const again = (x) => acts.open(acts.close(x));
ok(isOn(again(released)) && again(released).until === null && card(again(released)) === 'On. At most 50%.', 'opened again after Release: the saved limit applies, without an end time');
ok(!isOn(again(forgotten)) && use(again(forgotten)) === 88, 'opened again after Forget: no limit');
ok(isOn(again(saved)) && again(saved).until === null, 'closed while a saved timed limit is on: only the percentage comes back');
ok(!isOn(again(acts.release(s))) && acts.release(s).percent === 0, 'Release without a saved rule leaves nothing');
ok(acts.close(s).said === 'The app was closed, so its limit ended.' && acts.close(saved).said === '' && !isOn(again(s)), 'closing ends a limit that was not saved, with the app’s message');
ok(acts.keep(released, false).percent === 0 && isOn(acts.keep(saved, false)), 'switching “every time” off: a waiting rule goes, a limit in force stays until the app closes');
ok(acts.forget(acts.close(saved)).percent === 0 && !isOn(acts.open(acts.forget(acts.close(saved)))), 'Forget works while the app is closed');
ok(isOn(acts.limit(released, 30, 0)) && next(acts.limit(released, 30, 0)) === 30, 'Limit CPU takes a released rule back up, with the new share');
ok(acts.release(fresh()).percent === 0 && acts.forget(s) === s && acts.limit(acts.close(s), 50, 15).percent === 0, 'what the app does not offer does nothing');
ok(use(acts.limit(fresh(), 95, 0)) === 88 && now(acts.limit(fresh(), 95, 0))[0] === 'At most 95%', 'an app that needs less than its limit is not changed');

// ---- the line that says what to do next: it knows what is chosen and what is left
const ended = wait(s, 3);
ok(hint(fresh(), 50, 15) === 'Set to half for 15 minutes. Press Limit CPU.' && hint(fresh(), 20, 0) === 'Set to 20% while it runs. Press Limit CPU.' && hint(fresh(), 50, 0) === 'Set to half while it runs. Press Limit CPU.', 'the next step names the chosen share and time', hint(fresh(), 20, 0));
ok(hint(s, 50, 15).startsWith('Let 15 minutes pass') && hint(wait(s, 2), 50, 15).startsWith('Let the last 5 minutes pass'), 'and the minutes that are left', hint(wait(s, 2), 50, 15));
ok(hint(s, 20, 15) === 'Now 20% is chosen. Press Change to use it.', 'and a share that is chosen but not yet in force', hint(s, 20, 15));
ok(/over, and nothing is saved/.test(hint(ended, 50, 15)) && !/over/.test(hint(acts.wait(ended), 50, 15)), 'and that the time is over, with nothing saved', hint(ended, 50, 15));

// ---- the trade: half takes longer, and the figure adds up
ok(time(left(fresh())) === '1 h 25 min' && Math.abs(left(s) - (15 + (85 * 88 - 750) / 88)) < 1e-9 && left(s) > left(fresh()), 'the export is done later with a limit');
ok(Math.abs(left(s) - 5 - left(acts.wait(s))) < 1e-9 && Math.abs(left(wait(s, 3)) - (left(s) - 15)) < 1e-9, 'and the estimate is the same on the way');
ok(time(59.6) === '1 h 00 min' && time(61) === '1 h 01 min' && time(5) === '5 min', 'minutes and hours');

// ---- every state a visitor can reach in seven steps has words, a drawing without holes, and is never changed by the next step
const kinds = { limit: (x) => acts.limit(x, 50, 15), always: (x) => acts.limit(x, 30, 0), release: acts.release, save: (x) => acts.keep(x, !x.keep), forget: acts.forget, wait: acts.wait, door: (x) => (x.open ? acts.close(x) : acts.open(x)) };
let seen = 0, bad = ''; const known = new Set();
(function walk(x, deep, path) {
  const key = JSON.stringify([x, deep]); if (known.has(key)) return; known.add(key); seen++; const before = JSON.stringify(x), t = trace(x), said = [card(x), hint(x, 50, 15), hint(x, 20, 0), ...now(x), ...later(x)].join(' ');
  if (/NaN|undefined|null/.test(JSON.stringify(t) + said) || t.x < 0 || t.x > 100 || t.y < 0 || t.y > 100 || (t.line && t.line[0] !== 'M') || x.at > LONGEST || (x.open && !(left(x) > 0)) || (isOn(x) && use(x) > x.percent) || (!x.open && x.paused)) bad ||= path;
  if (deep) for (const [n, f] of Object.entries(kinds)) walk(f(x), deep - 1, path + ' ' + n);
  if (JSON.stringify(x) !== before) bad ||= path + ' (changed)';
})(fresh(), 7, '');
ok(!bad && seen > 1000, `every reachable state is sound (${seen})`, bad);
const last = wait(fresh(), 40); ok(last.at === LONGEST && acts.wait(last) === last && trace(wait(fresh(), 40)).from === 30, 'the sample hour ends, and the graph shows its last half');

// ---- the app's own words and behaviour
for (const q of ['"Limit CPU"', '"Release"', '"While it runs"', '"15 minutes"', '"Forget the saved rule"', '"Every time this app runs"', '"The rule is deleted."', '"Change"', '$"Released. Your saved {r.Percent}% limit applies again when the app is closed and opened, or when you choose Limit CPU."', 'min left. "', '$"On. At most {r.Percent}%"', '$"A share of all {cores} logical processors together. The app gets slower while it needs more."']) ok(main.includes(q), 'the Apps page says ' + q);
for (const q of ['$"The time is over: the {was}% CPU limit is off."', '" The saved rule stays and applies when the app is opened again."', '"The app was closed, so its limit ended."']) ok(engine.includes(q), 'the app’s message is ' + q);
ok(['Release for one app keeps the saved rule too', 'Forget deletes the saved limit, the memory alert stays', 'opened anew, the app is under its saved rule again', 'and ends by itself, with a message'].every((n) => checks.includes(n)), 'the app’s own checks test the same behaviour');
ok(/int Kept => Keep \? Stored \?\? Percent : 0;/.test(engine) && /string Line => string\.Join\("\|", Kept, AlertMb, Path\)/.test(engine) && /r\.Stored = minutes > 0 && r\.Keep \? r\.Kept : null;/.test(engine), 'a saved rule holds the share and no minutes');
for (const k of [fresh(), acts.keep(fresh(), true), saved]) ok(engine.includes('"' + kept(k) + '"'), 'the words under “Every time this app runs” are the app’s: ' + kept(k));
ok(acts.close(acts.keep(fresh(), true)).keep === false && next(acts.limit(acts.keep(fresh(), true), 40, 0)) === 40, 'switched on first, the rule is saved by Limit CPU, and forgotten without it');

// ---- the page: labelled, and complete without scripts
const part = html.match(/<section id="budget"[\s\S]*?<\/section>/)[0], esc = (t) => t.replaceAll('&', '&amp;');
ok(/kicker">Timed limit, simulated</.test(part) && /simulated\.<\/figcaption>/.test(part) && part.includes('<p>Simulated data, minute by minute</p>') && part.includes('this page can’t read or change your PC'), 'every picture is labelled as simulated where it stands');
ok(part.includes(`d="${half(false)}"`) && part.includes(`d="${half(true)}"`) && part.includes(`d="${trace(fresh()).line}"`), 'the drawings in the page are those of the script, so nothing jumps when it starts');
for (const t of [card(fresh()), hint(fresh(), 50, 15), card(released), ...now(fresh()), ...later(fresh()), time(left(fresh()))]) ok(part.includes(esc(t)), 'the page has the first state: ' + t);
ok(part.includes('<div class="bench" hidden>') && /<article[\s\S]*Release[\s\S]*<article[\s\S]*Forget the saved rule/.test(part) && part.includes('type="range" min="0" max="100" step="0.5" value="50"'), 'without scripts: no dead button, and the difference in words');
console.log(`budget: ${passed} checks passed, ${failed} failed`); process.exit(failed ? 1 : 0);
