// The popup: shows the live battery with the chosen hero and saves every choice
// straight away. The background script picks the changes up from storage.

import { HEROES, PACKS, heroById } from '../lib/cast.js';
import { buildScene, heroScene, describe, percent, isHidden, STYLES, PALETTES, LEVEL_COLORS } from '../lib/scenes.js';
import { toSVG } from '../lib/shapes.js';
import { loadSettings, saveSettings, WIDGET_ORIGINS } from '../lib/settings.js';
import { browserName, batteryHiddenBy } from '../lib/browser.js';

// Where the popup sends people when their browser hides the battery level.
const HIDDEN_HELP = 'https://dhriti007.github.io/voltlings/#brave';

const $ = (id) => document.getElementById(id);
const params = new URLSearchParams(location.search);

let settings;
let live = { level: 1, charging: true, chargingTime: null, dischargingTime: null };
let tryLevel = null; // 0..1 while the "Try a charge level" slider is in use
let pack; // which hero pack the roster shows

const shown = () => (tryLevel == null ? live : { level: tryLevel, charging: false, chargingTime: null, dischargingTime: null });

// The battery shapes need a level to be worth looking at. When the browser hides
// the real one, the small pictures use this instead.
const SAMPLE = { level: 0.6, charging: false };
const forTiles = () => (isHidden(shown()) ? SAMPLE : shown());

// ---------- drawing ----------

function renderStage(pop = false) {
  const hero = heroById(settings.hero);
  const battery = shown();
  const words = describe(battery, hero);

  document.documentElement.style.setProperty('--stage', hero.stage);
  $('heroName').textContent = hero.name;
  $('heroPower').textContent = hero.power;
  $('art').innerHTML = toSVG(buildScene(settings, battery), { label: words.title });
  $('headline').textContent = words.headline;
  $('detail').textContent =
    tryLevel == null
      ? words.detail
      : isHidden(live)
        ? `Preview at ${words.pct}%.`
        : `Preview at ${words.pct}%. Your battery is at ${percent(live)}%.`;
  $('why').hidden = !(tryLevel == null && isHidden(live));

  if (pop) {
    const art = $('art');
    art.classList.remove('pop');
    void art.offsetWidth; // restart the animation
    art.classList.add('pop');
  }
}

function renderPacks() {
  $('packs').innerHTML = PACKS.map(
    (p) => `<label><input type="radio" name="pack" value="${p.id}"><span>${p.name}</span></label>`
  ).join('');
  check('pack', pack);
}

function renderRoster() {
  $('roster').innerHTML = HEROES.filter((h) => h.pack === pack).map(
    (h) => `
    <label class="tile" style="--tile:${h.stage}" title="${h.name}: ${h.power}">
      <input type="radio" name="hero" value="${h.id}" aria-label="${h.name}, ${h.power}">
      <span class="tile-art">${toSVG(heroScene(h.id, undefined, { pad: 4 }))}</span>
    </label>`
  ).join('');
  check('hero', settings.hero);
}

function renderStyles() {
  const hero = heroById(settings.hero);
  $('styles').innerHTML = STYLES.map(
    (st) => `
    <label class="tile" style="--tile:${hero.stage}">
      <input type="radio" name="style" value="${st.id}">
      <span class="tile-art">${toSVG(buildScene({ ...settings, style: st.id }, forTiles()))}</span>
      <span class="tile-name">${st.name}</span>
    </label>`
  ).join('');
  check('style', settings.style);
}

function renderSwatches() {
  const hero = heroById(settings.hero);
  const { good, warn, low } = LEVEL_COLORS;
  $('swatches').innerHTML = PALETTES.map((p) => {
    const paint =
      p.id === 'auto' ? `conic-gradient(${good} 0 33.4%, ${warn} 0 66.7%, ${low} 0)` : p.id === 'hero' ? hero.color : p.color;
    return `
    <label class="swatch" style="--c:${paint}" title="${p.name}">
      <input type="radio" name="palette" value="${p.id}" aria-label="${p.name}">
      <span></span>
    </label>`;
  }).join('');
  check('palette', settings.palette);
}

function check(name, value) {
  const input = document.querySelector(`input[name="${name}"][value="${value}"]`);
  if (input) input.checked = true;
}

function syncSwitches() {
  $('badge').checked = settings.badge;
  $('widget').checked = settings.widget;
  $('sizes').hidden = !settings.widget;
  check('size', settings.widgetSize);
}

function renderAll(pop) {
  renderStage(pop);
  renderStyles();
  renderSwatches();
  syncSwitches();
}

// ---------- changes ----------

function update(patch, { pop = false } = {}) {
  settings = { ...settings, ...patch };
  saveSettings(patch);
  renderAll(pop);
}

function listen() {
  $('packs').addEventListener('change', (e) => {
    pack = e.target.value;
    renderRoster();
  });
  $('roster').addEventListener('change', (e) => update({ hero: e.target.value }, { pop: true }));
  $('styles').addEventListener('change', (e) => update({ style: e.target.value }, { pop: true }));
  $('swatches').addEventListener('change', (e) => update({ palette: e.target.value }));
  $('sizes').addEventListener('change', (e) => update({ widgetSize: e.target.value }));
  $('badge').addEventListener('change', (e) => update({ badge: e.target.checked }));

  $('widget').addEventListener('change', async (e) => {
    const note = $('widgetNote');
    note.hidden = true;
    if (!e.target.checked) {
      update({ widget: false });
      chrome.permissions.remove(WIDGET_ORIGINS).catch(() => {});
      return;
    }
    // Chrome asks the person before the battery may be drawn on web pages.
    let allowed = false;
    try {
      allowed = await chrome.permissions.request(WIDGET_ORIGINS);
    } catch (err) {
      console.warn(err);
    }
    if (allowed) {
      update({ widget: true });
    } else {
      e.target.checked = false;
      note.textContent = `${browserName() || 'Your browser'} needs your OK to show the battery on web pages. Switch it on again to allow it.`;
      note.hidden = false;
    }
  });

  $('try').addEventListener('input', (e) => {
    tryLevel = Number(e.target.value) / 100;
    $('live').hidden = false;
    renderStage();
    renderStyles();
  });

  $('live').addEventListener('click', () => {
    tryLevel = null;
    $('live').hidden = true;
    $('try').value = sliderHome();
    renderStage(true);
    renderStyles();
  });

  // The background script may flip the widget switch (after the permission prompt).
  chrome.storage.onChanged.addListener((changes, area) => {
    if (area === 'local' && 'widget' in changes && changes.widget.newValue !== settings.widget) {
      settings.widget = !!changes.widget.newValue;
      syncSwitches();
    }
  });
}

// ---------- battery ----------

// Where the "Try a charge level" slider rests when it is not in use.
const sliderHome = () => percent(isHidden(live) ? SAMPLE : live);

function watchBattery() {
  // popup.html?level=42&charging=1 shows a fixed state, handy while designing heroes.
  // Add &hidden=Brave to see what the popup says in a browser that hides the battery.
  if (params.has('level')) {
    live = {
      level: Number(params.get('level')) / 100,
      charging: params.get('charging') === '1',
      chargingTime: params.has('full') ? Number(params.get('full')) * 60 : null,
      dischargingTime: params.has('left') ? Number(params.get('left')) * 60 : null,
      hiddenBy: params.get('hidden') || null,
    };
    return;
  }
  if (!navigator.getBattery) return;
  // Brave answers with made-up numbers; `hiddenBy` says so (see lib/browser.js).
  Promise.all([navigator.getBattery(), batteryHiddenBy()]).then(([b, hiddenBy]) => {
    const read = () => {
      live = {
        level: b.level,
        charging: b.charging,
        chargingTime: Number.isFinite(b.chargingTime) ? b.chargingTime : null,
        dischargingTime: Number.isFinite(b.dischargingTime) ? b.dischargingTime : null,
        hiddenBy,
      };
      if (tryLevel == null) {
        $('try').value = sliderHome();
        renderStage();
        renderStyles();
      }
    };
    for (const ev of ['levelchange', 'chargingchange', 'chargingtimechange', 'dischargingtimechange']) b.addEventListener(ev, read);
    read();
  });
}

// ---------- start ----------

settings = await loadSettings();
pack = heroById(settings.hero).pack;
watchBattery();
renderPacks();
renderRoster();
$('why').href = HIDDEN_HELP;
$('try').value = sliderHome();
renderAll();
listen();
