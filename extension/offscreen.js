// Hidden page that reads the battery. A service worker has no access to
// navigator.getBattery(), so Chrome lets an extension open an offscreen
// document for exactly this. It only reports numbers to the background script.

import { batteryHiddenBy } from './lib/browser.js';

let battery = null;
let hiddenBy = null; // 'Brave' when the browser makes the numbers up (see lib/browser.js)

const snapshot = (b) => ({
  level: b.level,
  charging: b.charging,
  chargingTime: Number.isFinite(b.chargingTime) ? b.chargingTime : null,
  dischargingTime: Number.isFinite(b.dischargingTime) ? b.dischargingTime : null,
  hiddenBy,
  at: Date.now(),
});

function report() {
  if (!battery) return;
  chrome.runtime.sendMessage({ type: 'battery', state: snapshot(battery) }).catch(() => {});
}

chrome.runtime.onMessage.addListener((msg) => {
  if (msg && msg.type === 'battery-please') report();
});

if (navigator.getBattery) {
  Promise.all([navigator.getBattery(), batteryHiddenBy()]).then(([b, hidden]) => {
    battery = b;
    hiddenBy = hidden;
    for (const ev of ['levelchange', 'chargingchange', 'chargingtimechange', 'dischargingtimechange']) {
      b.addEventListener(ev, report);
    }
    report();
  });
}
