// Background service worker: keeps the toolbar icon, badge and web-page widget
// in step with the battery and with the choices made in the popup.

import { loadSettings, saveSettings, WIDGET_ORIGINS } from './lib/settings.js';
import { buildScene, iconScene, describe } from './lib/scenes.js';
import { heroById } from './lib/cast.js';
import { paint, hasImages } from './lib/shapes.js';
import { usePicture, forgetPictures } from './lib/picture-store.js';

const WIDGET_SCRIPT = 'voltlings-widget';
const TICK = 'voltlings-tick';

// ---------- battery reader ----------

let opening = null;

async function ensureReader() {
  const open = await chrome.runtime.getContexts({ contextTypes: ['OFFSCREEN_DOCUMENT'] });
  if (open.length) return;
  opening ??= chrome.offscreen
    .createDocument({
      url: 'offscreen.html',
      reasons: ['BATTERY_STATUS'],
      justification: 'Reads the battery level so it can be shown on the toolbar icon.',
    })
    .catch((err) => console.warn('Voltlings: could not open the battery reader', err))
    .finally(() => (opening = null));
  await opening;
}

const askReader = () => chrome.runtime.sendMessage({ type: 'battery-please' }).catch(() => {});

// ---------- drawing ----------

function iconPixels(scene, size) {
  const canvas = new OffscreenCanvas(size, size);
  const ctx = canvas.getContext('2d');
  paint(ctx, scene, size / scene.w);
  return ctx.getImageData(0, 0, size, size);
}

// What the floating battery on web pages gets to show. A drawing is a list of
// outlines, and the page script draws those itself. A drawing with somebody's own
// picture in it is painted here instead and handed over as one finished picture:
// the page script cannot read the picture store, and a web page may not let it load
// a picture from an address. Painted at twice the largest size, so it stays sharp.
const WIDGET_PIXELS = 1.64;

async function widgetView(scene, extras) {
  if (!hasImages(scene)) return { ...scene, ...extras };
  const canvas = new OffscreenCanvas(Math.ceil(scene.w * WIDGET_PIXELS), Math.ceil(scene.h * WIDGET_PIXELS));
  paint(canvas.getContext('2d'), scene, WIDGET_PIXELS);
  const bytes = new Uint8Array(await (await canvas.convertToBlob({ type: 'image/png' })).arrayBuffer());
  let text = '';
  for (let i = 0; i < bytes.length; i += 0x8000) text += String.fromCharCode(...bytes.subarray(i, i + 0x8000));
  return { w: scene.w, h: scene.h, png: btoa(text), ...extras };
}

async function syncWidgetScript(settings) {
  const allowed = await chrome.permissions.contains(WIDGET_ORIGINS);
  const registered = (await chrome.scripting.getRegisteredContentScripts({ ids: [WIDGET_SCRIPT] })).length > 0;
  const wanted = settings.widget && allowed;
  if (wanted && !registered) {
    await chrome.scripting.registerContentScripts([
      { id: WIDGET_SCRIPT, js: ['content/widget.js'], matches: WIDGET_ORIGINS.origins, runAt: 'document_idle', persistAcrossSessions: true },
    ]);
    // Tabs that are already open get the widget straight away.
    const tabs = await chrome.tabs.query({ url: WIDGET_ORIGINS.origins });
    await Promise.allSettled(tabs.map((tab) => chrome.scripting.executeScript({ target: { tabId: tab.id }, files: ['content/widget.js'] })));
  } else if (!wanted && registered) {
    await chrome.scripting.unregisterContentScripts({ ids: [WIDGET_SCRIPT] });
  }
  return wanted;
}

async function refresh() {
  const [settings, { battery }] = await Promise.all([loadSettings(), chrome.storage.local.get('battery')]);
  const widgetOn = await syncWidgetScript(settings);
  if (!battery) return;

  // The hero may be a picture that the person added. Its pixels are read once, and
  // again after the popup says that pictures have changed (see the storage listener).
  await usePicture(settings.hero, { paint: true });

  const hero = heroById(settings.hero);
  const words = describe(battery, hero);
  const icon = iconScene(settings, battery, { bar: !settings.badge });

  await Promise.all([
    chrome.action.setIcon({ imageData: { 16: iconPixels(icon, 16), 32: iconPixels(icon, 32) } }),
    chrome.action.setTitle({ title: `${words.title}\n${words.detail}` }),
    chrome.action.setBadgeText({ text: settings.badge ? words.badge.text : '' }),
    chrome.action.setBadgeBackgroundColor({ color: words.badge.color }),
    chrome.action.setBadgeTextColor({ color: words.badge.textColor }),
    chrome.storage.local.set({
      widgetView: widgetOn ? await widgetView(buildScene(settings, battery), { title: words.title, size: settings.widgetSize }) : null,
    }),
  ]);
}

// One refresh at a time, in order.
let queue = Promise.resolve();
const refreshSoon = () => (queue = queue.then(refresh).catch((err) => console.warn('Voltlings: refresh failed', err)));

// ---------- events ----------

async function wake() {
  await ensureReader();
  askReader();
  refreshSoon();
}

chrome.runtime.onInstalled.addListener(() => {
  chrome.alarms.create(TICK, { periodInMinutes: 1 });
  wake();
});

chrome.runtime.onStartup.addListener(() => {
  chrome.alarms.create(TICK, { periodInMinutes: 1 });
  wake();
});

// Safety net: once a minute, make sure the reader is still open and the icon is current.
chrome.alarms.onAlarm.addListener((alarm) => {
  if (alarm.name === TICK) wake();
});

chrome.runtime.onMessage.addListener((msg) => {
  if (msg && msg.type === 'battery') chrome.storage.local.set({ battery: msg.state }).then(refreshSoon);
});

chrome.storage.onChanged.addListener((changes, area) => {
  // A picture was added, changed or removed in the popup: read it afresh.
  if (area === 'local' && 'picturesAt' in changes) forgetPictures();
  if (area === 'sync' || (area === 'local' && ('widget' in changes || 'picturesAt' in changes))) refreshSoon();
});

const coversWidget = (perms) => (perms.origins || []).some((o) => WIDGET_ORIGINS.origins.includes(o));

// The popup can close while Chrome shows its permission prompt, so finish the job here.
chrome.permissions.onAdded.addListener((perms) => {
  if (coversWidget(perms)) saveSettings({ widget: true });
});

chrome.permissions.onRemoved.addListener((perms) => {
  if (coversWidget(perms)) saveSettings({ widget: false });
});
