// Voltlings for phones, and for any browser tab.
//
// The same heroes as the extension, drawn by the extension's own code, on a page
// that can be added to the home screen. Where the battery comes from:
//
//   live       the browser reports it and keeps it up to date (Android phones,
//              laptops; Chrome, Edge, Samsung Internet, Opera and their relatives)
//   handed in  a Shortcut read it and opened this page with the number in the
//              link, after the # (iPhone and iPad, where no browser can read it)
//   unknown    the browser hides it or does not have it; the page says so
//
// The Android app shows this same page (see "inside the Android app" below).
//
// Nothing is sent anywhere. Choices are kept in this browser's own storage.

import { HEROES, PACKS, MY_PACK, heroById, knowsHero, myHeroes, drawHero } from '../extension/lib/cast.js';
import { buildScene, heroScene, iconScene, describe, percent, STYLES, PALETTES, LEVEL_COLORS } from '../extension/lib/scenes.js';
import { toSVG, paint, place, fill, rrect } from '../extension/lib/shapes.js';
import { browserName, batteryHiddenBy, isApplePhoneOrTablet, isAndroid } from '../extension/lib/browser.js';
import { loadPictures, usePicture, addPicture, exportPicture, pictureInfo } from '../extension/lib/picture-store.js';
import { mineTiles, mineNote, whyNot, picturesIn, editPicture } from '../extension/lib/picture-ui.js';

const $ = (id) => document.getElementById(id);

// ---------- saved choices ----------

const DEFAULTS = { hero: 'citro', style: 'sidekick', palette: 'auto' };
const SAVED = 'voltlings.choices';
const HANDED = 'voltlings.handedIn';

const valid = {
  hero: (v) => knowsHero(v),
  style: (v) => STYLES.some((s) => s.id === v),
  palette: (v) => PALETTES.some((p) => p.id === v),
};

function clean(choices) {
  const out = {};
  for (const key of Object.keys(DEFAULTS)) if (choices && valid[key](choices[key])) out[key] = choices[key];
  return out;
}

// Storage can be switched off (private windows, strict settings); some browsers
// then refuse even to hand over `localStorage`. So the store is named, and looked
// up inside the try. Without storage the page still works, it just starts from
// the defaults each time.
function recall(store, key) {
  try {
    return JSON.parse(window[store].getItem(key));
  } catch {
    return null;
  }
}

function keep(store, key, value) {
  try {
    window[store].setItem(key, JSON.stringify(value));
  } catch {
    // nowhere to save, carry on
  }
}

// ---------- what we know ----------

// Inside the Android app, the phone's helper. Everywhere else there is none.
const phone = window.VoltlingsAndroid;

let settings = { ...DEFAULTS }; // the saved ones are read in start()
let pack; // which hero pack the roster shows
let live = null; // the browser's own reading, kept current by events
let handed = null; // { level, charging, at } from a Shortcut
let missing = { why: 'checking' }; // why there is no live reading: checking | hidden | apple | browser
let linkTrouble = false; // the link had "level=" with nothing after it
let tryLevel = null; // 0..1 while the "Try a charge level" slider is in use
let standing = false; // full-screen mode

const MINUTE = 60 * 1000;
const STALE = 10 * MINUTE;

// The battery to draw, or null when there is nothing honest to show.
function shown() {
  if (tryLevel != null) return { level: tryLevel, charging: false };
  if (live) return live;
  if (handed) return { level: handed.level, charging: handed.charging };
  return null;
}

// Stands in for a battery when only the hero should be drawn (see scenes.js).
const NO_BATTERY = { hiddenBy: 'unknown' };
const SAMPLE = { level: 0.6, charging: false };

// ---------- the link a Shortcut opens ----------
//
// .../app/#hero=mocha&style=peek&color=grape&level=62
//
// Everything sits after the #, which browsers never send to a server.
//   level     0 to 100, what the Shortcut read
//   charging  1 or 0 (optional)
//   hero, style, color   the look, so the link works in a browser that has
//                        never seen the choices made on this page

// A phone set to another number system writes other digits (٦٢, ६२). Each kind of
// digit sits in a row of ten, zero first, so its place in the row is its value.
const isDigit = (codePoint) => /\p{Nd}/u.test(String.fromCodePoint(codePoint));
function plainDigits(text) {
  return text.replace(/\p{Nd}/gu, (digit) => {
    const at = digit.codePointAt(0);
    let zero = at;
    while (zero > 0 && isDigit(zero - 1)) zero--;
    return String((at - zero) % 10);
  });
}

function readLink() {
  const text = location.hash.replace(/^#/, '');
  if (!text) return;
  const q = new URLSearchParams(text);

  const look = clean({ hero: q.get('hero'), style: q.get('style'), palette: q.get('color') });
  if (Object.keys(look).length) {
    settings = { ...settings, ...look };
    keep('localStorage', SAVED, settings);
  }

  if (q.has('level')) {
    const number = plainDigits(String(q.get('level'))).replace(/[,٫]/, '.').match(/\d+(\.\d+)?/);
    if (number) {
      handed = {
        level: Math.max(0, Math.min(100, parseFloat(number[0]))) / 100,
        charging: /^(1|true|yes|on)$/i.test((q.get('charging') || '').trim()),
        at: Date.now(),
      };
      keep('sessionStorage', HANDED, handed);
      linkTrouble = false;
    } else {
      linkTrouble = true;
    }
  }

  // Tidy the address bar, so a reload or a bookmark does not replay an old reading.
  try {
    history.replaceState(null, '', location.pathname + location.search);
  } catch {
    // leave it
  }
}

function shortcutLink() {
  return `${location.origin}${location.pathname}#hero=${settings.hero}&style=${settings.style}&color=${settings.palette}&level=`;
}

// ---------- words ----------

const DEVICE = /\biPad\b|\bMacintosh\b/.test(navigator.userAgent) ? 'iPad' : 'iPhone';

function ageOf(reading) {
  const mins = Math.floor((Date.now() - reading.at) / MINUTE);
  if (mins < 1) return 'Read just now.';
  if (mins < 60) return `Read ${mins} min ago.`;
  return `Read at ${new Date(reading.at).toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' })}.`;
}

// What the stage says. `link` is an optional button under the text.
function wording(hero) {
  const battery = shown();

  if (tryLevel != null) {
    const words = describe(battery, hero);
    const real = live || handed;
    return { ...words, detail: real ? `Preview at ${words.pct}%. Your battery is at ${percent(real)}%.` : `Preview at ${words.pct}%.` };
  }

  if (live) {
    const words = describe(live, hero);
    // A phone that is full and plugged in looks exactly like a browser that hides the battery.
    const looksStuck = !phone && isAndroid() && live.charging && percent(live) === 100;
    return looksStuck ? { ...words, link: { text: 'Always at 100%?', act: 'stuck' } } : words;
  }

  if (handed) {
    const words = describe(handed, hero);
    const old = Date.now() - handed.at >= STALE;
    const low = !handed.charging && words.pct <= 20 ? ' Plug in soon.' : '';
    return { ...words, detail: ageOf(handed) + (old ? ' Run your shortcut again for a fresh one.' : low) };
  }

  const cant = { headline: `${hero.name} can't see the battery.`, title: `${hero.name}, ${hero.power}`, pct: null };
  if (missing.why === 'hidden') {
    const where = isAndroid() ? 'Chrome or Samsung Internet' : 'Chrome or Edge';
    return { ...cant, detail: `${missing.by} hides the battery level from web pages. Open Voltlings in ${where} to see your real charge.` };
  }
  if (missing.why === 'apple') {
    if (linkTrouble) {
      return {
        ...cant,
        detail: 'Your link arrived without a number. In your shortcut, put Battery Level at the very end of the link.',
        link: { text: 'Show the steps', act: 'guide' },
      };
    }
    return {
      ...cant,
      headline: `${hero.name} can't see the battery yet.`,
      detail: `${DEVICE}s keep the battery level from web pages. A small Shortcut can hand it over.`,
      link: { text: 'Show me how', act: 'guide' },
    };
  }
  if (missing.why === 'browser') {
    return { ...cant, detail: `${browserName() || 'This browser'} doesn't share the battery level. Open Voltlings in Chrome or Edge instead.` };
  }
  return { ...cant, headline: '', detail: '' }; // still checking
}

// ---------- drawing ----------

function renderStage(pop = false) {
  const hero = heroById(settings.hero);
  const battery = shown();
  const words = wording(hero);

  document.documentElement.style.setProperty('--stage', hero.stage);
  document.querySelector('meta[name="theme-color"]').content = hero.stage;
  $('heroName').textContent = hero.name;
  $('heroPower').textContent = hero.power;
  $('art').innerHTML = toSVG(buildScene(settings, battery || NO_BATTERY), { label: words.title });
  $('headline').textContent = words.headline;
  $('detail').textContent = words.detail;

  const link = $('statusLink');
  link.hidden = !words.link;
  if (words.link) {
    link.textContent = words.link.text;
    link.dataset.act = words.link.act;
  }

  renderTab(battery, words);

  if (pop) {
    const art = $('art');
    art.classList.remove('pop');
    void art.offsetWidth; // restart the animation
    art.classList.add('pop');
  }
}

// In a browser tab: the charge in the tab's title and the hero's face as its icon.
let lastIcon = '';
function renderTab(battery, words) {
  if (phone) return; // no tab to draw on
  document.title = battery && tryLevel == null ? `${words.pct}% - Voltlings` : 'Voltlings';
  const key = JSON.stringify([settings.hero, settings.palette, battery && tryLevel == null ? [percent(battery), !!battery.charging] : null]);
  if (key === lastIcon) return;
  lastIcon = key;
  try {
    const canvas = document.createElement('canvas');
    canvas.width = canvas.height = 64;
    const scene = iconScene(settings, battery && tryLevel == null ? battery : NO_BATTERY, { bar: true });
    paint(canvas.getContext('2d'), scene, 64 / scene.w);
    document.querySelector('link[rel="icon"]').href = canvas.toDataURL('image/png');
  } catch {
    // the icon file stays
  }
}

function renderPacks() {
  $('packs').innerHTML = [...PACKS, MY_PACK].map(
    (p) => `<label><input type="radio" name="pack" value="${p.id}"><span>${p.name}</span></label>`
  ).join('');
  check('pack', pack);
}

function renderRoster() {
  const mine = pack === MY_PACK.id;
  $('roster').innerHTML = mine
    ? mineTiles()
    : HEROES.filter((h) => h.pack === pack)
        .map(
          (h) => `
    <label class="tile" style="--tile:${h.stage}">
      <input type="radio" name="hero" value="${h.id}" aria-label="${h.name}, ${h.power}">
      <span class="tile-art">${toSVG(heroScene(h.id, undefined, { pad: 4 }))}</span>
    </label>`
        )
        .join('');
  check('hero', settings.hero);
  say(mine ? mineNote(HERE) : '');
}

// The line under the hero picker.
function say(text) {
  $('mineNote').textContent = text;
  $('mineNote').hidden = !text;
}

function renderStyles() {
  const hero = heroById(settings.hero);
  const battery = shown() || SAMPLE;
  $('styles').innerHTML = STYLES.map(
    (st) => `
    <label class="tile" style="--tile:${hero.stage}">
      <input type="radio" name="style" value="${st.id}">
      <span class="tile-art">${toSVG(buildScene({ ...settings, style: st.id }, battery))}</span>
      <span class="tile-name">${st.name}</span>
    </label>`
  ).join('');
  check('style', settings.style);
}

function renderSwatches() {
  const hero = heroById(settings.hero);
  const { good, warn, low } = LEVEL_COLORS;
  $('swatches').innerHTML = PALETTES.map((p) => {
    const colour =
      p.id === 'auto' ? `conic-gradient(${good} 0 33.4%, ${warn} 0 66.7%, ${low} 0)` : p.id === 'hero' ? hero.color : p.color;
    return `
    <label class="swatch" style="--c:${colour}" title="${p.name}">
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

// A picture of the chosen hero for the Home Screen icon of an iPhone shortcut:
// the same tile as the app's own icon, in the hero's colours.
function renderHeroIcon() {
  if ($('ios').hidden) return;
  const hero = heroById(settings.hero);
  const peek = buildScene({ ...settings, style: 'peek' }, { level: 0.8, charging: false });
  const k = 112 / peek.w;
  const tile = {
    w: 128,
    h: 128,
    shapes: [fill(rrect(0, 0, 128, 128), hero.stage), ...place(peek.shapes, (128 - peek.w * k) / 2, (128 - peek.h * k) / 2 + 1, k)],
  };
  try {
    const canvas = document.createElement('canvas');
    canvas.width = canvas.height = 512;
    paint(canvas.getContext('2d'), tile, 4);
    $('heroIcon').src = canvas.toDataURL('image/png');
    $('heroIcon').alt = `Home Screen icon with ${hero.name}`;
  } catch {
    $('heroIcon').hidden = true;
  }
}

// The slider rests on the real level when there is one.
function restSlider() {
  const real = live || handed;
  $('try').value = percent(real || SAMPLE);
}

function renderAll(pop) {
  renderStage(pop);
  renderStyles();
  renderSwatches();
  $('link').textContent = shortcutLink();
  renderHeroIcon();
}

// ---------- changes ----------

function update(patch, { pop = false } = {}) {
  settings = { ...settings, ...patch };
  if (phone) phone.save(JSON.stringify(settings));
  else keep('localStorage', SAVED, settings);
  renderAll(pop);
  renderSpot();
}

// ---------- my pictures ----------

// What a picture's owner calls the thing in their hand.
const HERE = phone || isAndroid() ? 'this phone' : isApplePhoneOrTablet() ? `this ${DEVICE}` : 'this computer';

// A picture's pixels are read when it is picked, not before. The tab's icon and the
// Home Screen picture are painted on a canvas, so the decoded picture is wanted too.
async function choose(hero) {
  await usePicture(hero, { paint: true });
  update({ hero }, { pop: true });
  check('hero', hero);
}

async function addFiles(files) {
  if (!files.length) return;
  pack = MY_PACK.id;
  check('pack', pack);
  $('roster').classList.add('busy');
  let first = null;
  const trouble = [];
  for (const file of files) {
    try {
      const id = await addPicture(file);
      first = first || id;
      await givePhone(id);
    } catch (err) {
      trouble.push(whyNot(err, file.name));
      if (err.why !== 'unreadable') break; // full, or nowhere to save: the next file would fare the same
    }
  }
  $('roster').classList.remove('busy');
  renderRoster();
  if (first) await choose(first);
  if (trouble.length) say(trouble[0] + (trouble.length > 1 ? ` ${trouble.length - 1} more could not be added either.` : ''));
}

async function changePicture(id) {
  if (settings.hero !== id) await choose(id);
  editPicture(id, async (what) => {
    if (what === 'removed') {
      if (phone && phone.forget) phone.forget(id);
      if (settings.hero === id) update({ hero: DEFAULTS.hero }, { pop: true });
    } else {
      await usePicture(id, { paint: true });
      await givePhone(id);
    }
    lastIcon = '';
    renderRoster();
    renderAll();
    renderSpot();
  });
}

function listen() {
  $('packs').addEventListener('change', (e) => {
    pack = e.target.value;
    renderRoster();
  });
  $('roster').addEventListener('change', (e) => choose(e.target.value));
  $('roster').addEventListener('click', (e) => {
    const button = e.target.closest('button');
    if (!button) return;
    // Inside the Android app the phone's own picker is asked (see voltlingsPicked below).
    if ('add' in button.dataset) phone && phone.choose ? phone.choose() : $('pictureFile').click();
    if (button.dataset.edit) changePicture(button.dataset.edit);
  });
  $('pictureFile').addEventListener('change', (e) => {
    const files = [...e.target.files];
    e.target.value = ''; // so that the same file can be picked again
    addFiles(files);
  });
  // On a computer, pictures can be dropped on the page or pasted.
  document.addEventListener('dragover', (e) => e.preventDefault());
  document.addEventListener('drop', (e) => {
    e.preventDefault();
    addFiles(picturesIn(e.dataTransfer));
  });
  document.addEventListener('paste', (e) => {
    if (e.target.closest && e.target.closest('input[type=text]')) return; // text being pasted into a name
    addFiles(picturesIn(e.clipboardData));
  });
  $('styles').addEventListener('change', (e) => update({ style: e.target.value }, { pop: true }));
  $('swatches').addEventListener('change', (e) => update({ palette: e.target.value }));

  $('try').addEventListener('input', (e) => {
    tryLevel = Number(e.target.value) / 100;
    $('live').hidden = false;
    renderStage();
    renderStyles();
  });

  $('live').addEventListener('click', () => {
    tryLevel = null;
    $('live').hidden = true;
    restSlider();
    renderStage(true);
    renderStyles();
  });

  $('statusLink').addEventListener('click', (e) => {
    if (e.currentTarget.dataset.act === 'stuck') return $('stuck').showModal();
    if (standing) stand(false);
    $('ios').open = true;
    $('ios').scrollIntoView({ behavior: 'smooth', block: 'start' });
  });

  $('copy').addEventListener('click', copyLink);
  $('stand').addEventListener('click', () => stand(!standing));
  $('installBtn').addEventListener('click', install);

  // A Shortcut may open a fresh link in a tab that is already showing Voltlings.
  window.addEventListener('hashchange', async () => {
    const before = handed;
    readLink();
    await usePicture(settings.hero, { paint: true });
    pack = heroById(settings.hero).pack;
    check('pack', pack);
    renderRoster();
    restSlider();
    renderAll(true);
    if (handed && handed !== before) {
      // A reading just came in: the steps did their job, show the hero.
      $('ios').open = false;
      window.scrollTo(0, 0);
    }
  });

  // Coming back to the page: the reading has aged, and the screen lock was let go.
  document.addEventListener('visibilitychange', () => {
    if (document.visibilityState !== 'visible') return;
    if (tryLevel == null) renderStage();
    if (standing) stayAwake(true);
  });
  window.addEventListener('pageshow', (e) => {
    if (e.persisted && tryLevel == null) renderStage();
  });

  // Keeps "Read 3 min ago" honest while the page stays open.
  setInterval(() => {
    if (handed && !live && tryLevel == null && document.visibilityState === 'visible') renderStage();
  }, MINUTE / 2);
}

async function copyLink() {
  const box = $('link');
  const button = $('copy');
  let copied = false;
  try {
    await navigator.clipboard.writeText(box.textContent);
    copied = true;
  } catch {
    // Older browsers: select the text and ask the browser to copy the selection.
    try {
      getSelection().selectAllChildren(box);
      copied = document.execCommand('copy');
    } catch {
      copied = false;
    }
  }
  button.textContent = copied ? 'Link copied' : 'Press and hold the link to copy it';
  clearTimeout(copyLink.timer);
  copyLink.timer = setTimeout(() => (button.textContent = 'Copy my link'), 2600);
}

// ---------- battery ----------

function watchBattery() {
  if (phone) return settle(); // the phone has told us already
  if (!navigator.getBattery) {
    missing = { why: isApplePhoneOrTablet() ? 'apple' : 'browser' };
    return settle();
  }
  Promise.all([navigator.getBattery(), batteryHiddenBy()])
    .then(([b, hiddenBy]) => {
      if (hiddenBy) {
        missing = { why: 'hidden', by: hiddenBy };
        return settle();
      }
      const read = () => {
        live = {
          level: b.level,
          charging: b.charging,
          chargingTime: Number.isFinite(b.chargingTime) ? b.chargingTime : null,
          dischargingTime: Number.isFinite(b.dischargingTime) ? b.dischargingTime : null,
        };
        if (tryLevel == null) {
          restSlider();
          renderStage();
          renderStyles();
        }
      };
      for (const ev of ['levelchange', 'chargingchange', 'chargingtimechange', 'dischargingtimechange']) b.addEventListener(ev, read);
      read();
      settle();
    })
    .catch(() => {
      missing = { why: 'browser' };
      settle();
    });
}

// Once it is known where the battery comes from, show the help that fits.
function settle() {
  const apple = isApplePhoneOrTablet();
  $('ios').hidden = !apple;
  if (apple) {
    for (const el of document.querySelectorAll('.device')) el.textContent = DEVICE;
    if (!handed) $('ios').open = true;
    renderHeroIcon();
  }
  if (tryLevel == null) {
    restSlider();
    renderStage();
    renderStyles();
  }
  renderInstall();
}

// ---------- home screen ----------

let installPrompt = null;

const isInstalled = () => matchMedia('(display-mode: standalone), (display-mode: fullscreen)').matches || navigator.standalone === true;

function renderInstall() {
  const box = $('install');
  const button = $('installBtn');
  // iPhones get the Shortcut steps instead; an installed app has nothing left to install.
  if (phone || isInstalled() || isApplePhoneOrTablet()) return void (box.hidden = true);

  if (installPrompt) {
    box.hidden = false;
    button.hidden = false;
    button.textContent = isAndroid() ? 'Add to home screen' : 'Install Voltlings';
    $('installText').textContent = isAndroid()
      ? 'Put Voltlings on your home screen. It opens like an app and works without a connection.'
      : 'Install Voltlings as an app. It gets its own window and works without a connection.';
  } else if (isAndroid()) {
    box.hidden = false;
    button.hidden = true;
    $('installText').textContent = "Open your browser's menu and choose Add to Home screen. Voltlings then opens like an app and works without a connection.";
  } else {
    box.hidden = true;
  }
}

async function install() {
  if (!installPrompt) return;
  const prompt = installPrompt;
  installPrompt = null;
  prompt.prompt();
  try {
    await prompt.userChoice;
  } catch {
    // dismissed
  }
  renderInstall();
}

window.addEventListener('beforeinstallprompt', (e) => {
  e.preventDefault(); // keep the browser's own banner away; the button below offers it
  installPrompt = e;
  renderInstall();
});

window.addEventListener('appinstalled', () => {
  installPrompt = null;
  renderInstall();
});

// ---------- full screen ----------
//
// For a phone on its charger: only the hero, as big as the screen allows, and the
// screen stays on. Not every browser can do both (iPhones cannot hide their
// bars), so each part is tried on its own.

let wakeLock = null;
let asking = null; // a request for the lock that has not been answered yet

async function stayAwake(on) {
  if (phone) return;
  try {
    if (!on) {
      if (wakeLock) await wakeLock.release();
      wakeLock = null;
      return;
    }
    // The phone lets go of the lock by itself whenever the page is hidden, so it is
    // asked for again on the way back. Never more than one request at a time.
    if (!('wakeLock' in navigator) || asking || (wakeLock && !wakeLock.released)) return;
    asking = navigator.wakeLock.request('screen');
    wakeLock = await asking;
    asking = null;
    if (!standing) stayAwake(false); // full screen was closed while the phone was still answering
  } catch {
    asking = null; // the phone said no (battery saver, for example)
  }
}

async function stand(on) {
  standing = on;
  document.body.classList.toggle('stand', on);
  $('stand').textContent = on ? 'Close' : 'Full screen';
  $('stand').setAttribute('aria-pressed', String(on));
  window.scrollTo(0, 0);
  if (phone) return phone.full(on); // hides the bars and keeps the screen on
  stayAwake(on);
  try {
    if (on && document.documentElement.requestFullscreen) await document.documentElement.requestFullscreen({ navigationUI: 'hide' });
    if (!on && document.fullscreenElement) await document.exitFullscreen();
  } catch {
    // stays in the page, which is fine
  }
}

// The back button or Esc leaves the browser's full screen; follow it.
document.addEventListener('fullscreenchange', () => {
  if (!document.fullscreenElement && standing) stand(false);
});

// ---------- inside the Android app ----------
//
// The app (android/ in this repository) puts the hero on the phone's own battery icon. This
// page is its screen. Its helper, window.VoltlingsAndroid, tells what the phone knows, saves
// the choices for the icon and opens the right settings; it calls voltlingsChanged() whenever
// there is news. See MainActivity.java.

let spot = null; // the last answer of phone.state()
let waiting = false; // the hero has been away from the icon for more than a moment
let waitTimer;

function askPhone() {
  spot = JSON.parse(phone.state());
  for (const side of ['top', 'right', 'bottom', 'left']) document.documentElement.style.setProperty(`--safe-${side}`, `${spot[side]}px`);
  live = { level: spot.percent / 100, charging: spot.charging, chargingTime: spot.fullIn > 0 ? spot.fullIn : null, dischargingTime: null };
}

function renderSpot() {
  if (!phone) return;
  const { name } = heroById(settings.hero);
  const running = spot.allowed && spot.state !== 'off';
  let title, text;
  if (!spot.allowed) {
    title = `Put ${name} on your battery icon`;
    text = 'Android wants you to allow this yourself. You do it once.';
  } else if (!running) {
    title = 'Almost there';
    text = `If ${name} isn't on your battery icon in a few seconds, open settings and switch Voltlings off and on again.`;
  } else if (!spot.shown) {
    title = `${name} is off your battery icon`;
    text = "You see your phone's own icon again.";
  } else if (waiting) {
    title = `${name} is waiting a moment`;
    text = `Something else is using that corner of the screen. ${name} comes back by itself.`;
  } else if (spot.state === 'lost') {
    title = `Move ${name} onto your battery icon`;
    text = "Your phone doesn't say where its icon is. The arrows below move your hero.";
  } else {
    title = `${name} is on your battery icon`;
    text = 'Look at the top of your screen. Pick another hero, battery or colour and the icon follows.';
    // Some phones have a very small icon. Say so, or the battery styles seem to do nothing.
    const called = (id) => STYLES.find((s) => s.id === id)?.name;
    if (spot.look && spot.look !== settings.style && spot.style === settings.style) {
      text = `Look at the top of your screen. There is no room for ${called(settings.style)} up there, so your icon shows ${called(spot.look)}.`;
    }
  }
  document.body.classList.toggle('asking', !running);
  $('spot').hidden = false;
  $('spotTitle').textContent = title;
  $('spotText').textContent = text;
  $('spotSteps').hidden = running;
  $('spotMore').hidden = !running;
  $('spotSwitch').hidden = !running;
  $('spotShown').checked = spot.shown;
  const words = MAKERS[spot.maker] || MAKERS.other;
  $('spotWhere').innerHTML = words.where;
  $('spotAllow').innerHTML = `${words.allow} Then come back here.`;
  $('spotStayText').innerHTML = `${words.closes} ${words.stay} If your hero is gone, switch Voltlings on again in the Accessibility settings.`;
  $('tuneSize').textContent = `${spot.size}%`;
  $('tuneReset').hidden = spot.size === 100 && !spot.dx && !spot.dy;
}

// Each phone maker has its own names for the same settings. `spot.maker` says whose phone this is.
const ALLOW = 'Switch it on and tap <b>Allow</b>. Android shows the same long warning for every app that asks for this.';
const CLOSES = 'Some phones close apps to save battery, and that takes your hero away too.';
const MAKERS = {
  samsung: {
    where: 'Tap <b>Installed apps</b>, then <b>Voltlings</b>.',
    allow: ALLOW,
    closes: CLOSES,
    stay: 'Open App info, tap <b>Battery</b> and choose <b>Unrestricted</b>.',
  },
  // Xiaomi, Redmi and POCO
  xiaomi: {
    where: 'Tap <b>Downloaded apps</b>, then <b>Voltlings</b>.',
    allow: 'Switch it on. Your phone shows a warning with a 10-second wait first. Accept it, then tap <b>Allow</b>.',
    closes: 'Xiaomi, Redmi and POCO phones close apps to save battery, and that takes your hero away too.',
    stay: 'Open App info. Switch on <b>Autostart</b> and set <b>Battery saver</b> to <b>No restrictions</b>.',
  },
  // realme, and OPPO and OnePlus, which share its system
  realme: {
    where: 'Tap <b>Voltlings</b>. It is under <b>Downloaded apps</b>.',
    allow: ALLOW,
    closes: 'Your phone closes apps to save battery, and that takes your hero away too.',
    stay: 'Open App info, tap <b>Battery usage</b> and switch on <b>Allow background activity</b>. Switch on <b>Allow auto launch</b> too, if it is there.',
  },
  other: {
    where: 'Tap <b>Voltlings</b>. It is under <b>Downloaded apps</b>.',
    allow: ALLOW,
    closes: CLOSES,
    stay: 'Open App info, tap <b>App battery usage</b> and choose <b>Unrestricted</b>.',
  },
};

// ---- pictures on the battery icon ----
//
// The app draws the hero on the battery icon by itself, also while this page is closed.
// So it gets its own copy of every picture: three small PNG files (the picture, the
// picture without its colours, its white edge) and a few lines of text that say how
// the hero is drawn in each mood. The text has the same form as the app's heroes.txt
// (see android/tools/make-assets.mjs), with one more kind of line for a picture.

// The same six frames as in heroes.txt.
const FRAMES = [
  { mood: 'charging', level: 0.6, charging: true },
  { mood: 'pumped', level: 0.92, charging: false },
  { mood: 'ok', level: 0.65, charging: false },
  { mood: 'ok', level: 0.35, charging: false },
  { mood: 'worried', level: 0.16, charging: false },
  { mood: 'drained', level: 0.05, charging: false },
];

function heroText(hero) {
  const lines = [];
  const known = new Map();
  const numberOf = (sh) => {
    const [x, y, s] = sh.tf || [0, 0, 1];
    const flags = (sh.under ? 'u' : '') + (sh.noKey ? 'k' : '');
    const file = (name) => name.split('/')[1] + '.png';
    const line = sh.img
      ? ['image', file(sh.img), sh.op ?? '', x, y, s, flags, sh.x, sh.y, sh.w, sh.h, file(sh.key.img), sh.key.x, sh.key.y, sh.key.w, sh.key.h].join('|')
      : ['shape', sh.fill || '', sh.stroke || '', sh.stroke ? sh.sw || 1 : '', sh.op ?? '', x, y, s, flags, sh.d].join('|');
    if (!known.has(line)) {
      known.set(line, lines.length);
      lines.push(line);
    }
    return known.get(line);
  };
  const frames = FRAMES.map((f) => 'frame|' + drawHero(hero, f, { bolt: false }).map(numberOf).join(' '));
  // after the usual fields: where the face is across, how much of the box a portrait shows, and no paws
  const who = ['hero', hero.id, hero.name, hero.power, hero.pack, hero.stage, hero.color, hero.skin, hero.faceY, hero.focus.x, hero.focus.size, 0].join('|');
  return [...lines, who, ...frames].join('\n') + '\n';
}

// Changes whenever the app's copy of a picture would come out differently.
const stampOf = (id) => JSON.stringify(pictureInfo(id));

function base64(bytes) {
  let text = '';
  for (let i = 0; i < bytes.length; i += 0x8000) text += String.fromCharCode(...bytes.subarray(i, i + 0x8000));
  return btoa(text);
}

async function givePhone(id) {
  if (!phone || !phone.picture) return;
  const files = await exportPicture(id);
  if (!files) return;
  phone.picture(JSON.stringify({ id, stamp: stampOf(id), text: heroText(heroById(id)), plain: base64(files.plain), grey: base64(files.grey), edge: base64(files.edge) }));
}

// When the page opens: the app's copies are brought in line with the pictures kept here.
async function syncPhone() {
  if (!phone || !phone.pictures) return;
  const has = JSON.parse(phone.pictures());
  for (const id of Object.keys(has)) if (!knowsHero(id)) phone.forget(id);
  for (const hero of myHeroes()) if (has[hero.id] !== stampOf(hero.id)) await givePhone(hero.id);
}

const TUNE = { size: [80, 160], dx: [-40, 40], dy: [-20, 20] };

function tune(patch) {
  for (const key of Object.keys(patch)) patch[key] = Math.max(TUNE[key][0], Math.min(TUNE[key][1], patch[key]));
  phone.save(JSON.stringify(patch));
  askPhone();
  renderSpot();
}

function listenToPhone() {
  window.voltlingsChanged = () => {
    const before = JSON.stringify(spot);
    const wasLost = spot.state === 'lost';
    askPhone();
    if (JSON.stringify(spot) === before) return;
    clearTimeout(waitTimer);
    waiting = false;
    if (spot.shown && ['aside', 'starting'].includes(spot.state)) {
      waitTimer = setTimeout(() => {
        waiting = true;
        renderSpot();
      }, 1800);
    }
    renderSpot();
    if (spot.state === 'lost' && !wasLost) $('tune').open = true;
    if (tryLevel == null) {
      restSlider();
      renderStage();
      renderStyles();
    }
  };
  window.voltlingsBack = () => stand(false);

  // The person has chosen pictures in the phone's own picker. The app says where this
  // page can read each one: an address inside the app, like the page's own files.
  window.voltlingsPicked = async (list) => {
    const files = [];
    const lost = [];
    for (const { url, name } of list) {
      try {
        const answer = await fetch(url);
        if (!answer.ok) throw new Error(String(answer.status));
        const blob = await answer.blob();
        files.push(new File([blob], name || 'picture', { type: blob.type }));
      } catch {
        lost.push(name);
      }
    }
    await addFiles(files);
    if (lost.length && !files.length) say(whyNot(null, lost[0]));
  };

  $('spotShown').addEventListener('change', (e) => {
    phone.save(JSON.stringify({ shown: e.target.checked }));
    window.voltlingsChanged();
  });

  $('spot').addEventListener('click', (e) => {
    const button = e.target.closest('button');
    if (!button) return;
    const { ask, tune: key, by } = button.dataset;
    if (ask) phone[ask]();
    if (key) tune({ [key]: spot[key] + Number(by) });
  });
  $('tuneReset').addEventListener('click', () => tune({ size: 100, dx: 0, dy: 0 }));

  // Holding a key down repeats it.
  let repeat;
  const stop = () => clearTimeout(repeat);
  $('spot').addEventListener('pointerdown', (e) => {
    const { tune: key, by } = e.target.closest('button')?.dataset || {};
    if (!key) return;
    const again = () => {
      tune({ [key]: spot[key] + Number(by) });
      repeat = setTimeout(again, 90);
    };
    stop();
    repeat = setTimeout(again, 450);
  });
  for (const ev of ['pointerup', 'pointercancel', 'pointerleave']) $('spot').addEventListener(ev, stop);
}

// ---------- start ----------

// A function, because the web engine of a phone that is not kept up to date knows no `await` outside of one.
async function start() {
  // The pictures that were added on this device are heroes too (see lib/picture-store.js).
  // They are read first, so that a saved choice or a link may name one of them.
  await loadPictures();
  settings = { ...DEFAULTS, ...clean(phone ? JSON.parse(phone.state()) : recall('localStorage', SAVED)) };

  if (phone) {
    document.body.classList.add('droid');
    askPhone();
    listenToPhone();
    renderSpot();
  }
  handed = recall('sessionStorage', HANDED);
  if (!handed || typeof handed.level !== 'number' || typeof handed.at !== 'number') handed = null;
  readLink();
  await usePicture(settings.hero, { paint: true });
  pack = heroById(settings.hero).pack;
  if (phone) syncPhone().catch(() => {});

  renderPacks();
  renderRoster();
  restSlider();
  renderAll();
  listen();
  watchBattery();
}
start();

// Offline support. Needs https (or localhost while working on it). The Android app has every file inside.
if (!phone && 'serviceWorker' in navigator && (location.protocol === 'https:' || ['localhost', '127.0.0.1'].includes(location.hostname))) {
  navigator.serviceWorker.register('sw.js').catch(() => {});
}
