// Landing page demo. It imports the extension's own drawing code, so what you
// see here is exactly what the extension draws.

import { HEROES, PACKS, heroById } from '../extension/lib/cast.js';
import { buildScene, heroScene, iconScene, describe, STYLES } from '../extension/lib/scenes.js';
import { toSVG } from '../extension/lib/shapes.js';
import { browserName, isAndroid, isApplePhoneOrTablet } from '../extension/lib/browser.js';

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

// The browsers the extension can be loaded into by hand. They all take the same
// zip; only the address of the extensions page and the last step differ.
// Brave is listed so that people who use it find out why it is different.
const BROWSERS = [
  { id: 'chrome', name: 'Chrome', page: 'chrome://extensions', pin: 'Click the puzzle-piece button in the toolbar and pin <strong>Voltlings</strong>.' },
  { id: 'edge', name: 'Edge', page: 'edge://extensions', pin: 'Click the puzzle-piece button in the toolbar and choose to show <strong>Voltlings</strong> there.' },
  { id: 'opera', name: 'Opera', page: 'opera://extensions', pin: 'Click the cube button in the toolbar and pin <strong>Voltlings</strong>.' },
  { id: 'vivaldi', name: 'Vivaldi', page: 'vivaldi://extensions', pin: 'Your hero appears next to the address bar.' },
  { id: 'brave', name: 'Brave', hidesBattery: true },
];

const $ = (id) => document.getElementById(id);
const onPhone = isAndroid() || isApplePhoneOrTablet();
const visitor = BROWSERS.find((b) => b.name === browserName()) || BROWSERS[0];

const state = { hero: 'citro', style: 'sidekick', pack: 'sources', level: 0.85, browser: visitor.id };

// ---------- links ----------

function wireLinks() {
  if (REPO_URL) {
    const zip = `${REPO_URL}/releases/latest/download/voltlings-extension.zip`;
    const windowsZip = `${REPO_URL}/releases/latest/download/Voltlings-Windows.zip`;
    $('download').href = zip;
    $('download2').href = zip;
    $('downloadWin').href = windowsZip;
    $('downloadWin2').href = windowsZip;
    $('downloadAndroid').href = `${REPO_URL}/releases/latest/download/Voltlings-Android.zip`;
    for (const a of document.querySelectorAll('[data-repo]')) Object.assign(a, { href: REPO_URL, hidden: false });
    for (const a of document.querySelectorAll('[data-issues]')) Object.assign(a, { href: `${REPO_URL}/issues`, hidden: false });
    for (const a of document.querySelectorAll('[data-releases]')) Object.assign(a, { href: `${REPO_URL}/releases`, hidden: false });
  }
  if (STORE_URL) {
    Object.assign($('store'), { href: STORE_URL, hidden: false });
    $('storeLink').href = STORE_URL;
    $('storeLine').hidden = false;
    $('download').classList.replace('primary', 'quiet');
  }

  // The first button names the visitor's own browser. In Brave it leads to the
  // explanation instead, because the extension cannot read the battery there.
  if (visitor.hidesBattery) {
    Object.assign($('download'), { textContent: `Voltlings and ${visitor.name}`, href: '#install' });
  } else {
    $('download').textContent = `Download for ${visitor.name}`;
  }

  // On a phone, the phone app comes first and opens straight away.
  if (onPhone) {
    Object.assign($('phone'), { textContent: 'Open Voltlings', href: 'app/' });
    $('phone').parentElement.prepend($('phone'));
    $('download').classList.replace('primary', 'quiet');
    $('downloadWin').classList.replace('primary', 'quiet');
  } else {
    // A code to point a phone's camera at only helps on a bigger screen.
    $('qr').hidden = false;
    $('qrHint').hidden = false;
  }
}

// ---------- the browser switch in "Install the browser extension" ----------

function drawBrowser() {
  const browser = BROWSERS.find((b) => b.id === state.browser) || BROWSERS[0];
  $('steps').hidden = !!browser.hidesBattery;
  $('braveNote').hidden = !browser.hidesBattery;
  if (browser.hidesBattery) return;
  $('manualIntro').textContent = STORE_URL
    ? 'Prefer to install it by hand? That takes four steps.'
    : `${browser.name} only installs with one click from a store, so for now it takes four steps.`;
  $('extPage').textContent = browser.page;
  $('pinStep').innerHTML = browser.pin;
}

// The extension's popup links here as .../#brave when a browser hides the battery.
// The browser scrolls to the spot by itself; this opens the right explanation.
function followHash() {
  if (location.hash !== '#brave') return;
  state.browser = 'brave';
  check('browser', 'brave');
  drawBrowser();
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
  // (the floating batteries are as big as their shape is, like the real ones)
  const floating = buildScene(settings, battery());
  for (const [id, zoom] of [['float', 0.69], ['winFloat', 0.95]]) {
    $(id).innerHTML = toSVG(floating);
    $(id).style.width = `${Math.round(floating.w * zoom)}px`;
  }
  $('winTray').innerHTML = toSVG(iconScene(settings, battery(), { bar: true }));
  $('winPct').textContent = `${words.pct}%`;
  $('phName').textContent = hero.name;
  $('phScene').innerHTML = toSVG(buildScene(settings, battery()));
  $('phMood').textContent = words.headline;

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
$('browsers').innerHTML = BROWSERS.map((b) => pill('browser', b.id, b.name)).join('');
check('pack', state.pack);
check('style', state.style);
check('browser', state.browser);
drawRoster();
wireLinks();
drawBrowser();
draw();
followHash();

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

$('browsers').addEventListener('change', (e) => {
  state.browser = e.target.value;
  drawBrowser();
});

$('level').addEventListener('input', (e) => {
  state.level = Number(e.target.value) / 100;
  draw();
});

window.addEventListener('hashchange', followHash);
