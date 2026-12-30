// The parts of the hero picker that deal with people's own pictures: the tiles of
// the "My pictures" pack, and the small window for changing a picture. The popup of
// the extension and the phone app both use them; each brings its own style sheet.

import { myHeroes, drawHero } from './cast.js';
import { inIcon } from './scenes.js';
import { toSVG, sticker } from './shapes.js';
import { pictureHero, tidyFocus, WHOLE } from './pictures.js';
import { thumbOf, pictureInfo, usePicture, changePicture, removePicture, MOST } from './picture-store.js';

export const esc = (s) => String(s).replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));

const PENCIL = '<svg viewBox="0 0 16 16" aria-hidden="true"><path d="M11.2 2.3l2.5 2.5-7.6 7.6-3.1.6.6-3.1z" fill="currentColor"/></svg>';
const PLUS = '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 5v14M5 12h14" fill="none" stroke="currentColor" stroke-width="3.4" stroke-linecap="round"/></svg>';

// ---------- the tiles ----------

// The tiles of the "My pictures" pack: one for each picture, with a small button to
// change it, and one that adds a picture.
export function mineTiles() {
  const tiles = myHeroes().map(
    (h) => `
    <div class="mine">
      <label class="tile" style="--tile:${h.stage}" title="${esc(h.name)}">
        <input type="radio" name="hero" value="${h.id}" aria-label="${esc(h.name)}, your own picture">
        <span class="tile-art"><img src="${thumbOf(h.id)}" alt="" draggable="false"></span>
      </label>
      <button type="button" class="tile-edit" data-edit="${h.id}" aria-label="Change ${esc(h.name)}" title="Rename, close-up or remove">${PENCIL}</button>
    </div>`
  );
  const add = `
    <button type="button" class="tile add" data-add aria-label="Add a picture" title="Add a picture">
      <span class="tile-art">${PLUS}</span>
    </button>`;
  return tiles.join('') + add;
}

// What to say under the tiles. `device` is "this computer" or "this phone".
export function mineNote(device) {
  if (!myHeroes().length) return `Add any picture from ${device}. It becomes your battery hero, and it stays on ${device}.`;
  return '';
}

// What to say when a picture could not be added.
export function whyNot(error, fileName) {
  const file = fileName ? `"${fileName}"` : 'That file';
  if (error && error.why === 'full') return `Voltlings keeps ${MOST} pictures at most. Remove one to add another.`;
  if (error && error.why === 'storage') return 'The picture could not be saved. Your browser may be out of space, or it is not keeping data for this page (a private window does that).';
  return `${file} could not be read as a picture. Try a PNG or JPEG file.`;
}

// The picture files in something that was dropped or pasted.
export function picturesIn(transfer) {
  return [...((transfer && transfer.files) || [])].filter((f) => /^image\//.test(f.type));
}

// ---------- changing a picture ----------

let editor = null;

function build() {
  const d = document.createElement('dialog');
  d.className = 'pic-editor';
  d.setAttribute('aria-labelledby', 'picTitle');
  d.innerHTML = `
    <form method="dialog">
      <h2 class="big" id="picTitle">Your picture</h2>
      <div class="pic-body">
        <div class="pic-view" data-view></div>
        <div class="pic-fields">
          <label class="pic-field">
            <span>Name</span>
            <input type="text" name="name" maxlength="18" autocomplete="off" spellcheck="false" enterkeyhint="done">
          </label>
          <label class="pic-field">
            <span>Close-up in small icons</span>
            <input type="range" name="close" min="100" max="450" step="5">
          </label>
          <div class="pic-icons" data-icons aria-hidden="true"></div>
          <p class="pic-hint" data-hint></p>
          <label class="pic-check" data-cut hidden>
            <input type="checkbox" name="cut">
            <span>Take the plain background away</span>
          </label>
        </div>
      </div>
      <div class="pic-actions">
        <button type="button" class="pic-remove" data-remove>Remove</button>
        <button class="pic-done" value="done">Done</button>
      </div>
    </form>`;
  document.body.append(d);
  return d;
}

// Opens the window for one picture. `changed(what)` is called after every change
// that was saved: 'name', 'focus', 'cut' or 'removed'.
export async function editPicture(id, changed = () => {}) {
  if (!pictureInfo(id)) return;
  await usePicture(id);
  editor = editor || build();
  const d = editor;
  const q = (sel) => d.querySelector(sel);
  const name = q('[name=name]'), close = q('[name=close]'), cut = q('[name=cut]'), remove = q('[data-remove]');
  let focus = tidyFocus(pictureInfo(id).focus);
  let busy = false;

  // The hero as it would be with the close-up that is being tried, before it is saved.
  const draft = () => pictureHero({ ...pictureInfo(id), focus });

  const draw = () => {
    const hero = draft();
    const near = focus.size < WHOLE.size - 0.5;
    const half = focus.size / 2;
    const ring = near
      ? `<rect x="${focus.x - half}" y="${focus.y - half}" width="${focus.size}" height="${focus.size}" rx="${focus.size * 0.22}" fill="none" stroke="#1F1B2E" stroke-width="3.4"/>` +
        `<rect x="${focus.x - half}" y="${focus.y - half}" width="${focus.size}" height="${focus.size}" rx="${focus.size * 0.22}" fill="none" stroke="#FFFFFF" stroke-width="1.7" stroke-dasharray="4 3"/>`
      : '';
    const view = q('[data-view]');
    view.style.setProperty('--stage', hero.stage);
    view.classList.toggle('near', near);
    view.innerHTML = toSVG({ w: 100, h: 100, shapes: sticker(drawHero(hero, { mood: 'ok' }, { bolt: false })) }).replace('</svg>', ring + '</svg>');
    const icon = toSVG({ w: 100, h: 100, shapes: inIcon(hero) });
    q('[data-icons]').innerHTML = `<span class="pic-icon big">${icon}</span><span class="pic-icon dark">${icon}</span><span class="pic-icon small">${icon}</span>`;
    q('[data-hint]').textContent = near ? 'Drag the frame to the part you want to see.' : 'Small icons show the whole picture.';
  };

  const fill = () => {
    const info = pictureInfo(id);
    name.value = info.name;
    close.value = Math.round((WHOLE.size / focus.size) * 100);
    q('[data-cut]').hidden = !info.canCut;
    cut.checked = !!info.cut;
    remove.textContent = 'Remove';
    remove.dataset.sure = '';
    draw();
  };

  const save = async (patch, what) => {
    await changePicture(id, patch);
    await usePicture(id);
    changed(what);
  };

  // Keeps the frame on the picture.
  const keepIn = () => {
    const half = focus.size / 2;
    focus.x = Math.max(half, Math.min(100 - half, focus.x));
    focus.y = Math.max(half, Math.min(100 - half, focus.y));
  };

  name.onchange = () => save({ name: name.value }, 'name').then(() => (name.value = pictureInfo(id).name));
  name.onkeydown = (e) => {
    if (e.key === 'Enter') {
      e.preventDefault(); // Enter ends the typing, it does not close the window
      name.blur();
    }
  };

  close.oninput = () => {
    const whole = Number(close.value) <= 100;
    focus = whole ? { ...WHOLE } : { ...focus, size: (WHOLE.size * 100) / Number(close.value) };
    keepIn();
    draw();
  };
  close.onchange = () => save({ focus: focus.size < WHOLE.size - 0.5 ? focus : null }, 'focus');

  const view = q('[data-view]');
  let dragging = false;
  const moveTo = (e) => {
    const box = view.getBoundingClientRect();
    focus.x = ((e.clientX - box.left) / box.width) * 100;
    focus.y = ((e.clientY - box.top) / box.height) * 100;
    keepIn();
    draw();
  };
  view.onpointerdown = (e) => {
    if (focus.size >= WHOLE.size - 0.5) return;
    dragging = true;
    view.setPointerCapture(e.pointerId);
    moveTo(e);
    e.preventDefault();
  };
  view.onpointermove = (e) => dragging && moveTo(e);
  view.onpointerup = view.onpointercancel = () => {
    if (!dragging) return;
    dragging = false;
    save({ focus }, 'focus');
  };

  cut.onchange = async () => {
    if (busy) return;
    busy = true;
    d.classList.add('busy');
    try {
      await save({ cut: cut.checked }, 'cut');
    } finally {
      busy = false;
      d.classList.remove('busy');
      fill();
    }
  };

  // Two taps, so that a slip of the finger does not cost a picture.
  let unsure;
  remove.onclick = async () => {
    if (!remove.dataset.sure) {
      remove.dataset.sure = '1';
      remove.textContent = 'Really remove?';
      clearTimeout(unsure);
      unsure = setTimeout(() => {
        remove.dataset.sure = '';
        remove.textContent = 'Remove';
      }, 4000);
      return;
    }
    clearTimeout(unsure);
    await removePicture(id);
    d.close();
    changed('removed');
  };

  fill();
  if (!d.open) d.showModal();
  q('.pic-done').focus();
}
