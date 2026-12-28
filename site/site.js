// Landing page demo. It imports the extension's own drawing code, so what you
// see here is exactly what the extension draws.

import { HEROES, PACKS, heroById } from '../extension/lib/cast.js';
import { buildScene, heroScene, iconScene, describe, STYLES } from '../extension/lib/scenes.js';
import { toSVG } from '../extension/lib/shapes.js';

// Paste the Chrome Web Store link here once the listing is live.
// The page then shows "Add to Chrome" as the main button.
const STORE_URL = '';

// On GitHub Pages (name.github.io/project) the repository address can be worked
// out from the page address. Anywhere else, set it by hand.
const REPO_URL = (() => {
  const host = location.hostname.match(/^([^.]+)\.github\.io$/);
  const project = location.pathname.split('/').filter(Boolean)[0];
  return host && project ? `https://github.com/${host[1]}/${project}` : '';
})();

const $ = (id) => document.getElementById(id);

const state = { hero: 'citro', style: 'sidekick', pack: 'sources', level: 0.85 };

// ---------- links ----------

function wireLinks() {
  if (REPO_URL) {
    const zip = `${REPO_URL}/releases/latest/download/voltlings-extension.zip`;
    const windowsZip = `${REPO_URL}/releases/latest/download/Voltlings-Windows.zip`;
    $('download').href = zip;
    $('download2').href = zip;
    $('downloadWin').href = windowsZip;
    $('downloadWin2').href = windowsZip;
    for (const a of document.querySelectorAll('[data-repo]')) Object.assign(a, { href: REPO_URL, hidden: false });
    for (const a of document.querySelectorAll('[data-releases]')) Object.assign(a, { href: `${REPO_URL}/releases`, hidden: false });
  }
  if (STORE_URL) {
    Object.assign($('store'), { href: STORE_URL, hidden: false });
    $('storeLink').href = STORE_URL;
    $('storeLine').hidden = false;
    $('download').classList.replace('primary', 'quiet');
    $('manualIntro').textContent = 'Prefer to install it by hand? That takes four steps.';
  }
}

// ---------- drawing ----------

const battery = () => ({ level: state.level, charging: false });

function draw(pop = false) {
  const hero = heroById(state.hero);
  const words = describe(battery(), hero);
  const settings = { hero: state.hero, style: state.style, palette: 'auto' };

  document.documentElement.style.setProperty('--stage', hero.stage);
  $('scene').innerHTML = toSVG(buildScene(settings, battery()), { label: `${hero.name}, ${hero.power}, at ${words.pct}%` });
  $('mood').textContent = words.headline;

  // the small illustrations further down follow along
  $('tbIcon').innerHTML = toSVG(iconScene(settings, battery()));
  Object.assign($('tbBadge'), { textContent: words.badge.text });
  Object.assign($('tbBadge').style, { background: words.badge.color, color: words.badge.textColor });
  $('float').innerHTML = toSVG(buildScene({ ...settings, style: 'sidekick' }, battery()));
  $('winFloat').innerHTML = toSVG(buildScene({ ...settings, style: 'sidekick' }, battery()));
  $('winTray').innerHTML = toSVG(iconScene(settings, battery(), { bar: true }));
  $('winPct').textContent = `${words.pct}%`;

  if (pop) {
    const scene = $('scene');
    scene.classList.remove('pop');
    void scene.offsetWidth; // restart the animation
    scene.classList.add('pop');
  }
}

const pill = (name, value, text) => `<label><input type="radio" name="${name}" value="${value}"><span>${text}</span></label>`;

function check(name, value) {
  const input = document.querySelector(`input[name="${name}"][value="${value}"]`);
  if (input) input.checked = true;
}

function drawRoster() {
  $('roster').innerHTML = HEROES.filter((h) => h.pack === state.pack)
    .map(
      (h) => `
    <label class="tile" title="${h.name}: ${h.power}">
      <input type="radio" name="hero" value="${h.id}" aria-label="${h.name}, ${h.power}">
      <span class="tile-art">${toSVG(heroScene(h.id, undefined, { pad: 4 }))}</span>
    </label>`
    )
    .join('');
  check('hero', state.hero);
}

// ---------- start ----------

$('packs').innerHTML = PACKS.map((p) => pill('pack', p.id, p.name)).join('');
$('styles').innerHTML = STYLES.map((s) => pill('style', s.id, s.name)).join('');
check('pack', state.pack);
check('style', state.style);
drawRoster();
wireLinks();
draw();

$('packs').addEventListener('change', (e) => {
  state.pack = e.target.value;
  drawRoster();
});

$('roster').addEventListener('change', (e) => {
  state.hero = e.target.value;
  draw(true);
});

$('styles').addEventListener('change', (e) => {
  state.style = e.target.value;
  draw(true);
});

$('level').addEventListener('input', (e) => {
  state.level = Number(e.target.value) / 100;
  draw();
});
