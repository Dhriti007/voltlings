// Floating battery on web pages. Only runs after the person switches it on in the
// popup and approves Chrome's permission prompt.
//
// It reads nothing from the page. The background script puts a ready-made drawing
// (a list of vector paths) in extension storage; this script only shows it, lets
// the person drag it, and remembers where they left it.
//
// When the hero is a picture that the person added, the drawing comes as one
// finished picture instead (see widgetView in background.js). It is put on a canvas
// straight from its bytes. Nothing is loaded from an address, so a page that is
// strict about where its pictures come from cannot stand in the way.

(() => {
  if (window.top !== window || window.__voltlingsWidget) return;
  window.__voltlingsWidget = true;

  const SVG = 'http://www.w3.org/2000/svg';
  const SIZES = { s: 0.48, m: 0.62, l: 0.82 }; // CSS pixels per drawing unit
  const EDGE = 6;

  let host = null;
  let svg = null;
  let canvas = null;
  let painted = null; // the finished picture that is on the canvas now
  let view = null;
  let pos = { right: 20, bottom: 20 };
  let hiddenHere = false;

  const alive = () => {
    try {
      return !!chrome.runtime.id;
    } catch {
      return false;
    }
  };

  function build() {
    host = document.createElement('voltlings-battery');
    const root = host.attachShadow({ mode: 'closed' });

    const sheet = new CSSStyleSheet();
    sheet.replaceSync(`
      :host {
        all: initial;
        position: fixed;
        z-index: 2147483647;
        display: block;
        cursor: grab;
        touch-action: none;
        user-select: none;
        -webkit-user-select: none;
        filter: drop-shadow(0 2px 5px rgb(20 16 40 / 0.28));
      }
      :host(.dragging) { cursor: grabbing; }
      svg, canvas { display: block; pointer-events: none; }
      [hidden] { display: none; }
      button {
        all: initial;
        position: absolute;
        top: -4px;
        right: -4px;
        width: 20px;
        height: 20px;
        border-radius: 50%;
        font: 700 14px/20px system-ui, sans-serif;
        text-align: center;
        color: #fff;
        background: #1f1b2e;
        cursor: pointer;
        opacity: 0;
        transition: opacity 0.12s ease;
      }
      :host(:hover) button, button:focus-visible { opacity: 1; }
      @media print { :host { display: none !important; } }
    `);
    root.adoptedStyleSheets = [sheet];

    svg = document.createElementNS(SVG, 'svg');
    svg.setAttribute('role', 'img');
    svg.setAttribute('stroke-linecap', 'round');
    svg.setAttribute('stroke-linejoin', 'round');

    canvas = document.createElement('canvas');
    canvas.setAttribute('role', 'img');
    canvas.hidden = true;
    painted = null;

    const close = document.createElement('button');
    close.type = 'button';
    close.textContent = '\u00d7';
    close.title = 'Hide on this page';
    close.setAttribute('aria-label', 'Hide the floating battery on this page');
    close.addEventListener('pointerdown', (e) => e.stopPropagation());
    close.addEventListener('click', () => {
      hiddenHere = true;
      remove();
    });

    root.append(svg, canvas, close);
    enableDrag();
    document.documentElement.append(host);
  }

  function remove() {
    if (host) host.remove();
    host = null;
    svg = null;
    canvas = null;
  }

  // A finished picture, as base64 text of a PNG file.
  function paint(png) {
    if (png === painted) return;
    painted = png;
    const onto = canvas;
    const bytes = Uint8Array.from(atob(png), (c) => c.charCodeAt(0));
    createImageBitmap(new Blob([bytes], { type: 'image/png' }))
      .then((picture) => {
        if (onto !== canvas || png !== painted) return; // a newer one has come in the meantime
        onto.width = picture.width;
        onto.height = picture.height;
        onto.getContext('2d').drawImage(picture, 0, 0);
      })
      .catch(() => {
        painted = null;
      });
  }

  function draw() {
    if (!view || hiddenHere || document.fullscreenElement) return remove();
    if (!host) build();

    const k = SIZES[view.size] || SIZES.m;
    const shown = view.png ? canvas : svg;
    svg.hidden = shown !== svg;
    canvas.hidden = shown !== canvas;
    shown.setAttribute('aria-label', view.title || 'Battery');
    shown.style.width = `${Math.round(view.w * k)}px`;
    shown.style.height = `${Math.round(view.h * k)}px`;
    host.title = view.title || '';

    if (view.png) {
      paint(view.png);
      return moveTo(pos);
    }

    svg.setAttribute('viewBox', `0 0 ${view.w} ${view.h}`);
    svg.replaceChildren(
      ...view.shapes.map((sh) => {
        const p = document.createElementNS(SVG, 'path');
        p.setAttribute('d', sh.d);
        p.setAttribute('fill', sh.fill || 'none');
        if (sh.stroke) {
          p.setAttribute('stroke', sh.stroke);
          p.setAttribute('stroke-width', sh.sw || 1);
        }
        if (sh.op != null && sh.op < 1) p.setAttribute('opacity', sh.op);
        if (sh.tf) p.setAttribute('transform', `translate(${sh.tf[0]} ${sh.tf[1]}) scale(${sh.tf[2]})`);
        if (sh.under) p.setAttribute('paint-order', 'stroke');
        return p;
      })
    );
    moveTo(pos);
  }

  // Keep the widget on screen, whatever the window size.
  function moveTo(next) {
    if (!host) return;
    const box = host.getBoundingClientRect();
    const maxRight = Math.max(EDGE, window.innerWidth - box.width - EDGE);
    const maxBottom = Math.max(EDGE, window.innerHeight - box.height - EDGE);
    pos = {
      right: Math.min(Math.max(EDGE, next.right), maxRight),
      bottom: Math.min(Math.max(EDGE, next.bottom), maxBottom),
    };
    host.style.right = `${pos.right}px`;
    host.style.bottom = `${pos.bottom}px`;
  }

  function enableDrag() {
    let start = null;
    host.addEventListener('pointerdown', (e) => {
      if (e.button !== 0) return;
      start = { x: e.clientX, y: e.clientY, right: pos.right, bottom: pos.bottom };
      host.setPointerCapture(e.pointerId);
      host.classList.add('dragging');
      e.preventDefault();
    });
    host.addEventListener('pointermove', (e) => {
      if (!start) return;
      moveTo({ right: start.right - (e.clientX - start.x), bottom: start.bottom - (e.clientY - start.y) });
    });
    const end = () => {
      if (!start) return;
      start = null;
      host.classList.remove('dragging');
      if (alive()) chrome.storage.local.set({ widgetPos: pos }).catch(() => {});
    };
    host.addEventListener('pointerup', end);
    host.addEventListener('pointercancel', end);
  }

  function onStorage(changes, area) {
    if (area !== 'local') return;
    if (!alive()) return shutDown();
    if (changes.widgetPos && changes.widgetPos.newValue) pos = changes.widgetPos.newValue;
    if (changes.widgetView) view = changes.widgetView.newValue || null;
    if (changes.widgetView || changes.widgetPos) draw();
  }

  // The extension was removed or reloaded: clean up and stop.
  function shutDown() {
    remove();
    try {
      chrome.storage.onChanged.removeListener(onStorage);
    } catch {}
    window.removeEventListener('resize', onResize);
    document.removeEventListener('fullscreenchange', draw);
  }

  const onResize = () => moveTo(pos);

  chrome.storage.onChanged.addListener(onStorage);
  window.addEventListener('resize', onResize);
  document.addEventListener('fullscreenchange', draw);

  chrome.storage.local
    .get(['widgetView', 'widgetPos'])
    .then((stored) => {
      if (stored.widgetPos) pos = stored.widgetPos;
      view = stored.widgetView || null;
      draw();
    })
    .catch(shutDown);
})();
