// Hidden page that reads the battery. A service worker has no access to
// navigator.getBattery(), so Chrome lets an extension open an offscreen
// document for exactly this. It only reports numbers to the background script.

const snapshot = (b) => ({
  level: b.level,
  charging: b.charging,
  chargingTime: Number.isFinite(b.chargingTime) ? b.chargingTime : null,
  dischargingTime: Number.isFinite(b.dischargingTime) ? b.dischargingTime : null,
  at: Date.now(),
});

let battery = null;

function report() {
  if (!battery) return;
  chrome.runtime.sendMessage({ type: 'battery', state: snapshot(battery) }).catch(() => {});
}

if (navigator.getBattery) {
  navigator.getBattery().then((b) => {
    battery = b;
    for (const ev of ['levelchange', 'chargingchange', 'chargingtimechange', 'dischargingtimechange']) {
      b.addEventListener(ev, report);
    }
    report();
  });
}

chrome.runtime.onMessage.addListener((msg) => {
  if (msg && msg.type === 'battery-please') report();
});
