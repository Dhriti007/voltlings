// Saved choices. Looks sync with the user's browser profile; the web-page widget
// switch stays on this computer, because the permission behind it is per computer.

export const DEFAULTS = { hero: 'citro', style: 'sidekick', palette: 'auto', badge: true, widgetSize: 'm' };
const LOCAL_DEFAULTS = { widget: false };

// Sites the floating battery may appear on. Asked for only when the user switches it on.
export const WIDGET_ORIGINS = { origins: ['*://*/*'] };

export async function loadSettings() {
  const [synced, local] = await Promise.all([chrome.storage.sync.get(DEFAULTS), chrome.storage.local.get(LOCAL_DEFAULTS)]);
  return { ...DEFAULTS, ...synced, ...LOCAL_DEFAULTS, ...local };
}

export async function saveSettings(patch) {
  const synced = {};
  const local = {};
  for (const [key, value] of Object.entries(patch)) (key in LOCAL_DEFAULTS ? local : synced)[key] = value;
  await Promise.all([
    Object.keys(synced).length ? chrome.storage.sync.set(synced) : null,
    Object.keys(local).length ? chrome.storage.local.set(local) : null,
  ]);
}
