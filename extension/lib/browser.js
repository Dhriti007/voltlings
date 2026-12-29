// Knows which browser Voltlings is running in.
//
// Two things depend on it: the wording ("Edge needs your OK"), and whether the
// battery reading can be trusted at all. The extension, the phone app and the
// website all use this one file.

const agent = (nav) => (nav && nav.userAgent) || '';
const brandList = (nav) => ((nav && nav.userAgentData && nav.userAgentData.brands) || []).map((b) => b.brand);

// A short name to show to people: 'Chrome', 'Edge', 'Brave', 'Opera', ...
// Returns null when the browser is not one we can name.
export function browserName(nav = globalThis.navigator) {
  const ua = agent(nav);
  const brands = brandList(nav);
  if (nav && nav.brave) return 'Brave';
  if (/\bEdg(A|iOS)?\//.test(ua) || brands.includes('Microsoft Edge')) return 'Edge';
  if (/\bOPR\//.test(ua) || brands.includes('Opera')) return 'Opera';
  if (/\bVivaldi\//.test(ua) || brands.includes('Vivaldi')) return 'Vivaldi';
  if (/\bSamsungBrowser\//.test(ua)) return 'Samsung Internet';
  if (/\bDuckDuckGo\//.test(ua)) return 'DuckDuckGo';
  if (/\b(Firefox|FxiOS)\//.test(ua)) return 'Firefox';
  if (/\b(Chrome|CriOS)\//.test(ua)) return 'Chrome';
  if (/\bSafari\//.test(ua)) return 'Safari';
  return null;
}

// iPhones and iPads. Every browser there is Safari underneath, and Safari does
// not have navigator.getBattery() at all. (An iPad can say it is a Mac, so
// touch support is checked too.)
export function isApplePhoneOrTablet(nav = globalThis.navigator) {
  const ua = agent(nav);
  return /\b(iPhone|iPad|iPod)\b/.test(ua) || (/\bMacintosh\b/.test(ua) && (nav.maxTouchPoints || 0) > 1);
}

export const isAndroid = (nav = globalThis.navigator) => /\bAndroid\b/.test(agent(nav));

// Some browsers answer navigator.getBattery() with made-up numbers, to stop
// websites from telling people apart by their battery:
//
//   Brave        always answers "100%, plugged in", on computers and on phones,
//                for extensions too. It is built into the browser.
//   DuckDuckGo   swaps the battery's answers for the same fixed ones on web pages.
//                Some privacy add-ons do this too.
//
// The real level cannot be read there, so Voltlings says so instead of showing a
// wrong 100%. Resolves to a name to show ('Brave', 'DuckDuckGo', 'A privacy
// tool'), or to null when the reading is real.
export async function batteryHiddenBy(nav = globalThis.navigator) {
  try {
    if (nav && nav.brave && (await nav.brave.isBrave())) return 'Brave';
  } catch {
    // not Brave
  }
  if (answersForAnything()) return /\bDuckDuckGo\//.test(agent(nav)) ? 'DuckDuckGo' : 'A privacy tool';
  return null;
}

// The browser's own battery only answers when asked about a real battery object.
// A stand-in written in JavaScript answers whatever it is asked about.
function answersForAnything() {
  try {
    const level = Object.getOwnPropertyDescriptor(globalThis.BatteryManager.prototype, 'level');
    level.get.call({});
    return true;
  } catch {
    return false;
  }
}
