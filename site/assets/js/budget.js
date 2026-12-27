/* The timed limit a visitor can try. Invented numbers for a sample PC, kept in this page only: nothing here reads a PC, talks to PerfLimiter or is stored.
   The upper part is plain functions, tested without a browser in tests/budget.mjs. What each button does follows src/Engine.cs, and the sentences in quotes on
   the card are those of src/Ui/MainWindow.cs. */
import { $, $$ } from './lib.js';

export const SAMPLE = { name: 'Example export', processors: 16, needs: 88, minutes: 90, memory: '1.2 GB' };      // it could use 88% of the sample processor, and has 90 minutes of work at that speed
export const LONGEST = 60, SPAN = 30, WAIT = 5;      // simulated minutes: where the sample ends, what the graph shows, one press of the button

/* ---- the sample. A state is never changed, so every step can be taken back. ---- */
export const fresh = () => ({ at: 5, open: true, percent: 0, stored: null, until: null, keep: false, paused: false, done: 5 * SAMPLE.needs, said: '', line: [{ from: 0, to: 5, use: SAMPLE.needs, limit: 0 }] });
export const isOn = (s) => s.open && s.percent > 0 && !s.paused;
export const use = (s) => (!s.open ? 0 : isOn(s) ? Math.min(SAMPLE.needs, s.percent) : SAMPLE.needs);
/* What would be in force after the app is closed and opened once more: the saved percent, or 0. A limit for some minutes never takes its place, so `stored` holds the saved one meanwhile. */
export const next = (s) => (s.keep ? s.stored ?? s.percent : 0);
/* A rule that is not saved ends with its limit. A saved one waits, and has no minutes: those are never saved. */
const end = (s) => ({ ...s, percent: next(s), stored: null, paused: next(s) > 0, until: null });
const run = (s, to) => ({ ...s, at: to, done: s.done + use(s) * (to - s.at), line: [...s.line, { from: s.at, to, use: s.open ? use(s) : null, limit: isOn(s) ? s.percent : 0 }] });
export const acts = {
  limit: (s, percent, minutes) => (s.open ? { ...s, percent, stored: minutes && s.keep ? next(s) : null, paused: false, until: minutes ? s.at + minutes : null, said: '' } : s),
  release: (s) => (isOn(s) ? { ...end(s), said: '' } : s),
  keep: (s, on) => (!s.open || on === s.keep ? s : !on && s.paused ? { ...s, keep: false, percent: 0, paused: false, said: '' } : { ...s, keep: on, stored: null, said: '' }),
  forget: (s) => (next(s) ? { ...s, percent: 0, stored: null, paused: false, until: null, keep: false, said: 'The rule is deleted.' } : s),
  wait(s, minutes = WAIT) {
    const to = Math.min(LONGEST, s.at + minutes); if (to <= s.at) return s;
    if (!isOn(s) || s.until == null || s.until > to) return { ...run(s, to), said: '' };
    const over = end(run(s, s.until)), said = `The time is over: the ${s.percent}% CPU limit is off.${over.paused ? ' The saved rule stays and applies when the app is opened again.' : ''}`;
    return { ...(s.until < to ? run(over, to) : over), said };
  },
  close: (s) => (!s.open ? s : { ...s, open: false, paused: false, until: null, percent: next(s), stored: null, keep: next(s) > 0, said: s.percent && !next(s) ? 'The app was closed, so its limit ended.' : '' }),
  open: (s) => (s.open ? s : { ...s, open: true, done: 0, said: '' }),
};
/* Minutes until the sample's work is done, if nothing else is changed. */
export function left(s) {
  const rest = SAMPLE.minutes * SAMPLE.needs - s.done; if (!s.open) return NaN;
  if (!isOn(s) || s.until == null) return rest / use(s);
  const timed = s.until - s.at; return rest <= timed * use(s) ? rest / use(s) : timed + (rest - timed * use(s)) / SAMPLE.needs;
}

/* ---- words ---- */
export const time = (m) => { const all = Math.round(m), h = Math.floor(all / 60); return h ? `${h} h ${String(all % 60).padStart(2, '0')} min` : `${all} min`; };
export const card = (s) => (s.paused ? `Released. Your saved ${s.percent}% limit applies again when the app is closed and opened, or when you choose Limit CPU.`
  : isOn(s) ? `${s.until != null ? `${Math.ceil(s.until - s.at)} min left. ` : ''}On. At most ${s.percent}%.` : `A share of all ${SAMPLE.processors} logical processors together. The app gets slower while it needs more.`);
export const kept = (s) => (!s.keep ? 'Off: the limit ends with the app.' : next(s) ? (s.stored && s.stored !== s.percent ? `Saved: at most ${s.stored}% whenever this app runs. The ${s.percent}% now is only for some minutes.` : 'Saved: the limit applies whenever this app runs.')
  : s.percent ? 'Not saved yet: a limit for some minutes is not kept. Choose “While it runs” and press Limit CPU to save this rule.' : 'Not saved yet. Press Limit CPU to save this rule.');
export const now = (s) => (!s.open ? ['Not running', 'Nothing to limit.'] : isOn(s) ? [`At most ${s.percent}%`, s.until != null ? `for ${Math.ceil(s.until - s.at)} more min` : 'until it closes'] : ['No limit', s.paused ? 'released, and running on' : 'running freely']);
export const later = (s) => (next(s) ? [`At most ${next(s)}%`, 'a saved rule, with no end time'] : ['No limit', 'nothing is saved']);
/* What to do next. `percent` and `minutes` are what is chosen on the card, which need not be in force yet. */
export function hint(s, percent, minutes) {
  if (s.at >= LONGEST) return 'The sample hour is over. Step back, or start over.';
  if (!s.open) return s.percent ? 'Its rule is saved. Open the app again.' : 'Open the app again: no limit comes back.';
  if (s.paused) return 'Released, but the rule is saved. Close the app and open it again.';
  if (isOn(s) && s.percent !== percent) return `Now ${percent}% is chosen. Press Change to use it.`;
  if (isOn(s) && s.keep && !next(s)) return 'Minutes are never saved. Choose “While it runs” and press Change to save it.';
  if (isOn(s) && s.keep) return s.until == null ? 'The saved limit has no end time. Press Release, or Forget the saved rule.' : 'Saved now. Press Release, step back, then press Forget the saved rule.';
  if (isOn(s)) return s.until == null ? 'This limit ends when the app closes. Release ends it now.' : `Let ${s.until - s.at < 15 ? 'the last ' : ''}${Math.ceil(s.until - s.at)} minutes pass, or switch on “Every time this app runs”.`;
  if (s.said.startsWith('The time is over')) return 'The 15 minutes are over, and nothing is saved.';
  return s.said === 'The rule is deleted.' ? 'Nothing will come back. Close the app and open it again to see.' : `Set to ${percent === 50 ? 'half' : `${percent}%`} ${minutes ? `for ${minutes} minutes` : 'while it runs'}. Press Limit CPU.`;
}

/* ---- the drawings: 600 x 200, 100% at the top. A little unrest inside each minute, none on the full ones, and never above a limit. ---- */
const unrest = (m, k) => Math.abs(Math.sin(Math.PI * m) * Math.sin(m * 9.1 + k)) + 0.35 * Math.abs(Math.sin(Math.PI * m) * Math.sin(m * 23.7 + k * 2));
const Y = (p) => +(200 - p * 2).toFixed(1);
export function trace(s) {
  const from = Math.max(0, s.at - SPAN), x = (m) => +(((m - from) / SPAN) * 600).toFixed(1); let line = '', area = '', limit = '', last = null;
  for (const part of s.line) {
    if (part.to <= from) continue;
    if (part.use == null) { if (last != null) area += `L${last} 200Z`; last = null; continue; }
    const points = []; for (let m = Math.max(part.from, from); m < part.to + 1e-9; m += 0.25) points.push([x(m), Y(part.use - unrest(m, 3) * (part.limit && part.limit <= SAMPLE.needs ? 1.5 : 7))]);
    const d = points.map((p) => p.join(' ')).join('L'); line += (last == null ? 'M' : 'L') + d; area += (last == null ? `M${points[0][0]} 200L` : 'L') + d; last = points.at(-1)[0];
    if (part.limit) limit += `M${points[0][0]} ${Y(part.limit)}H${last}`;
  }
  if (last != null && s.open) { const y = Y(use(s)); line += `L${last} ${y}`; area += `L${last} ${y}`; }
  if (last != null) area += `L${last} 200Z`;
  if (!s.open && s.line.at(-1).use != null) line += `L${x(s.at)} 200`;
  if (isOn(s)) limit += `M${x(s.at)} ${Y(s.percent)}H${s.until == null ? 600 : Math.min(600, x(s.until))}`;
  return { line, area, limit, from, x: ((s.at - from) / SPAN) * 100, y: 100 - use(s) };
}
/* The same two minutes, once without a limit and once with half. */
export function half(limited) { let d = 'M'; for (let i = 0; i <= 120; i++) { const m = i / 30 + 0.02, need = SAMPLE.needs - unrest(m, 1) * 13; d += `${i ? 'L' : ''}${i * 5} ${Y(limited ? 50 - Math.min(1.4, unrest(m, 1)) : need)}`; } return d; }

/* ---- the page ---- */
export function initBudget() {
  const box = $('#budget'), bench = $('.bench', box); if (!bench) return;
  const at = Object.fromEntries($$('[data-b]', bench).map((e) => [e.dataset.b, e])), put = (e, text) => { if (e.textContent !== text) e.textContent = text; };
  let steps = [fresh()], percent = 50, minutes = 15; const state = () => steps.at(-1);
  const can = (e, yes) => { if (e.type === 'checkbox') e.setAttribute('aria-disabled', !yes); else yes ? e.removeAttribute('aria-disabled') : e.setAttribute('aria-disabled', 'true'); };      // still focusable, so the keyboard keeps its place

  function draw(speak) {
    const s = state(), on = isOn(s), t = trace(s), u = use(s), [n1, n2] = now(s), [l1, l2] = later(s);
    put(at.use, s.open ? `CPU ${u.toFixed(1)}%   Memory ${SAMPLE.memory}` : 'Not running.');
    put(at.percent, `${percent}%`); at.share.style.setProperty('--fill', `${((percent - 5) / 90) * 100}%`); at.share.setAttribute('aria-valuetext', `${percent} percent of the processor`);
    for (const b of $$('[data-minutes]', bench)) b.setAttribute('aria-pressed', String(+b.dataset.minutes === minutes));
    put(at.limit, on ? 'Change' : 'Limit CPU'); can(at.limit, s.open && (!on || s.percent !== percent || (s.until != null) !== minutes > 0)); can(at.release, on);
    put(at.card, s.open ? card(s) : ''); at.keep.checked = s.keep; can(at.keep, s.open); put(at.kept, kept(s));
    const gone = !next(s); if (gone && document.activeElement === at.forget) at.limit.focus({ preventScroll: true }); at.forget.classList.toggle('gone', gone);
    put(at.now, n1); put(at.now2, n2); put(at.later, l1); put(at.later2, l2); at.nowbox.dataset.on = on; at.laterbox.dataset.on = next(s) > 0;
    put(at.uses, `${u}%`); put(at.free, `${100 - u}%`); put(at.left, s.open ? time(left(s)) : '–');
    at.line.setAttribute('d', t.line || 'M0 0'); at.area.setAttribute('d', t.area || 'M0 0'); at.cap.setAttribute('d', t.limit || 'M0 0'); at.dot.style.left = `${t.x}%`; at.dot.style.top = `${t.y}%`; at.dot.hidden = !s.open; at.plot.dataset.on = on;
    $$('.axis span', bench).forEach((e, i) => put(e, `${t.from + i * 10} min`));
    at.graph.setAttribute('aria-label', `Simulated: processor use of the example export from minute ${t.from} to minute ${s.at}. Now ${s.open ? `${u}%` : 'not running'}.`);
    put(at.open, s.open ? 'Close the app' : 'Open the app'); can(at.wait, s.at < LONGEST); can(at.back, steps.length > 1); can(at.over, steps.length > 1 || percent !== 50 || minutes !== 15);
    put(at.said, s.said); at.saidbox.classList.toggle('gone', !s.said); put(at.hint, hint(s, percent, minutes));
    if (speak) put(at.live, `Minute ${s.at}. ${s.said} Running now: ${n1}, ${n2}. Next time it opens: ${l1}, ${l2}.`);
  }
  const go = (change) => { const s = change(state()); if (s !== state()) steps.push(s); draw(true); };
  const press = {
    limit: () => go((s) => acts.limit(s, percent, minutes)), release: () => go(acts.release), forget: () => go(acts.forget), wait: () => go((s) => acts.wait(s)),
    open: () => go((s) => (s.open ? acts.close(s) : acts.open(s))), back: () => { if (steps.length > 1) steps.pop(); draw(true); }, over: () => { steps = [fresh()]; percent = 50; minutes = 15; at.share.value = 50; draw(true); },
  };
  bench.addEventListener('click', (e) => {
    const b = e.target.closest('button, input'); if (!b) return;
    if (b === at.keep) { if (b.getAttribute('aria-disabled') === 'true') e.preventDefault(); return; }
    if (b.dataset.minutes) { minutes = +b.dataset.minutes; draw(); } else if (press[b.dataset.b] && b.getAttribute('aria-disabled') !== 'true') press[b.dataset.b]();
  });
  at.keep.addEventListener('change', () => go((s) => acts.keep(s, at.keep.checked)));
  at.share.addEventListener('input', () => { percent = +at.share.value; draw(); });
  at.share.value = 50; draw(); bench.hidden = false;

  /* The divider is a slider of the browser, so touch, mouse and keys work the same way. Arrow keys move it by 5.
     Its spoken value names what is shown: a bare share of the picture would sound like a share of the processor. */
  const split = $('.split', box), bar = $('input', split);
  const place = () => { split.style.setProperty('--at', `${bar.value}%`); bar.setAttribute('aria-valuetext', `Divider at ${Math.round(bar.value)}%. ${+bar.value === 50 ? 'Both sides: up to 88% without a limit, up to 50% with half' : bar.value > 50 ? 'Mostly without a limit: the export uses up to 88%' : 'Mostly limited to half: the export uses up to 50%'}.`); };
  bar.addEventListener('keydown', (e) => { const by = { ArrowLeft: -5, ArrowDown: -5, ArrowRight: 5, ArrowUp: 5 }[e.key]; if (!by || e.altKey || e.ctrlKey || e.metaKey) return; e.preventDefault(); bar.value = +bar.value + by; place(); });
  bar.addEventListener('input', place); bar.value = 50; place(); bar.hidden = false;
}
