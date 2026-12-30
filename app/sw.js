// Lets Voltlings open without a connection once it has been opened with one.
//
// The newest files always win: every request goes to the network first, and each
// answer is put aside. With no connection (or a very slow one) the copy that was
// put aside is used instead. So there is no version number to remember to change
// when the app changes.

const CACHE = 'voltlings-app';
const WAIT = 4000; // ms to give the network before falling back on the saved copy

// Everything the app needs, fetched once at install, so that a single visit is
// enough to work offline. Files added later are picked up the first time they are
// asked for.
const CORE = [
  './',
  'app.css',
  'app.js',
  'manifest.webmanifest',
  'icons/icon-192.png',
  'icons/icon-512.png',
  'icons/apple-touch-icon.png',
  '../extension/lib/browser.js',
  '../extension/lib/cast.js',
  '../extension/lib/digits.js',
  '../extension/lib/pack-everyday.js',
  '../extension/lib/pack-sources.js',
  '../extension/lib/parts.js',
  '../extension/lib/picture-store.js',
  '../extension/lib/picture-ui.js',
  '../extension/lib/pictures.js',
  '../extension/lib/scenes.js',
  '../extension/lib/shapes.js',
  '../extension/fonts/gabarito-latin-wght-normal.woff2',
  '../extension/fonts/titan-one-latin-400-normal.woff2',
];

self.addEventListener('install', (event) => {
  event.waitUntil(
    caches
      .open(CACHE)
      .then((cache) => cache.addAll(CORE.map((url) => new Request(url, { cache: 'reload' }))))
      .then(() => self.skipWaiting())
  );
});

self.addEventListener('activate', (event) => {
  event.waitUntil(self.clients.claim());
});

self.addEventListener('fetch', (event) => {
  const request = event.request;
  if (request.method !== 'GET' || new URL(request.url).origin !== self.location.origin) return;
  event.respondWith(freshOrSaved(request));
});

async function freshOrSaved(request) {
  const cache = await caches.open(CACHE);
  // The page's address may carry extras (?source=...); the saved copy is the same page.
  const saved = () => cache.match(request, { ignoreSearch: request.mode === 'navigate' });

  const fresh = fetch(request).then((response) => {
    // Only whole, good answers are worth keeping. A failed save must not spoil the answer itself.
    if (response.status === 200) cache.put(request, response.clone()).catch(() => {});
    return response;
  });

  let timer;
  const tooSlow = new Promise((resolve) => (timer = setTimeout(resolve, WAIT, 'slow')));
  try {
    const first = await Promise.race([fresh, tooSlow]);
    if (first !== 'slow') return first;
    // Slow connection: show the saved copy now, keep the newer one for next time.
    fresh.catch(() => {});
    return (await saved()) || fresh;
  } catch (offline) {
    const copy = await saved();
    if (copy) return copy;
    throw offline;
  } finally {
    clearTimeout(timer);
  }
}
