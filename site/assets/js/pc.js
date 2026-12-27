import { reel } from './reel.js';

const menu = document.querySelector('.menu');
menu.addEventListener('click', (e) => { if (e.target.closest('a')) menu.open = false; });
menu.addEventListener('keydown', (e) => {
  if (e.key === 'Escape') { menu.open = false; menu.querySelector('summary').focus(); }
});
document.addEventListener('click', (e) => { if (!menu.contains(e.target)) menu.open = false; });

const platform = navigator.userAgentData?.platform || navigator.platform || navigator.userAgent || '';
const mobile = navigator.userAgentData?.mobile || /iPad|iPhone|Windows Phone|Android/i.test(navigator.userAgent);
if (!mobile && /Windows|Win32|Win64/i.test(platform)) {
  // Which Windows runs here is a guess by the browser. What the package is made for is a fact and stands below it.
  document.getElementById('pc-version').firstChild.textContent = 'Windows detected. Preview ';
} else if (!mobile && /Mac/i.test(platform) && navigator.maxTouchPoints < 2) {
  document.querySelector('.other').classList.add('yours');      // the link is there for everybody; a Mac visitor sees it first
}

for (const copy of document.querySelectorAll('.copy-hash')) {
  if (!navigator.clipboard?.writeText) break;
  copy.hidden = false;
  const label = copy.textContent, said = document.getElementById('copy-said');
  copy.addEventListener('click', async () => {
    const hash = copy.parentElement.querySelector('code');
    try {
      await navigator.clipboard.writeText(hash.textContent);
      copy.textContent = 'Copied';
      said.textContent = copy.dataset.what + ' hash copied.';
    } catch {
      const range = document.createRange();
      range.selectNodeContents(hash);
      const selection = getSelection();
      selection.removeAllRanges(); selection.addRange(range);
      copy.textContent = 'Selected';
      said.textContent = copy.dataset.what + ' hash selected. Copy it with your keyboard.';
    }
    setTimeout(() => { copy.textContent = label; said.textContent = ''; }, 2300);
  });
}

// Find my cooling options: a filter over what is already on the page. Nothing is read from the visitor's PC.
const find = document.getElementById('cooling');
const pick = find.querySelector('.find-pick');
function choose(name) {
  for (const b of pick.children) b.setAttribute('aria-pressed', b.dataset.find === name);
  for (const g of find.querySelectorAll('.find-group')) g.hidden = g.dataset.group !== name;
}
pick.addEventListener('click', (e) => { if (e.target.dataset.find) choose(e.target.dataset.find); });
pick.hidden = false;
find.classList.add('picked');
choose('board');

const playFilm = reel(document.getElementById('fs-film'));
for (const a of document.querySelectorAll('[data-watch]')) a.addEventListener('click', (e) => { e.preventDefault(); document.getElementById('fs-film').scrollIntoView({ block: 'center' }); playFilm(); });

// The timed limit to try comes last and on its own: if it can't be loaded, the rest of the page works, and its empty place goes.
import('./budget.js').then((m) => m.initBudget()).catch(() => { for (const e of document.querySelectorAll('.bench, .split-hint')) e.remove(); });
