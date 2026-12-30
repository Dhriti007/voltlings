// Keeps the pictures that people add, and gets them ready for drawing.
//
// The pictures stay on the person's own device: in the browser's database for this
// extension or this site (IndexedDB). Nothing is sent anywhere, and nothing is part
// of the choices that a browser syncs between devices.
//
// Two lists are kept, so that showing the hero picker stays light however many
// pictures there are:
//
//   pictures   one small record each: name, colours, size, and a small picture for the picker
//   pixels     the picture itself: as it is, without its colours, its white sticker edge,
//              and (when a plain background was taken away) the picture it was made from
//
// The pixels are only read for the picture that is in use.

import { setImage } from './shapes.js';
import { setMyHeroes } from './cast.js';
import { makePicture, pictureHero, nameFrom, freshName, tidyName, tidyFocus, isPictureId } from './pictures.js';

// The most pictures that are kept. Reached only by somebody who means it.
export const MOST = 60;
// A picture is brought down to this size before it is looked at: enough for a clean
// edge, and a phone's twelve-megapixel photo is no more work than a small drawing.
const WORK = 1024;
const KEEP_FILE = 1.5 * 1024 * 1024; // the file itself is kept for a second try, up to this size

const DB = 'voltlings';
const PARTS = ['plain', 'grey', 'edge'];

// ---------- the database ----------

function open() {
  return new Promise((done, fail) => {
    const asked = indexedDB.open(DB, 1);
    asked.onupgradeneeded = () => {
      asked.result.createObjectStore('pictures', { keyPath: 'id' });
      asked.result.createObjectStore('pixels', { keyPath: 'id' });
    };
    asked.onsuccess = () => done(asked.result);
    asked.onerror = () => fail(asked.error);
    asked.onblocked = () => fail(new Error('The picture store is busy.'));
  });
}

// One piece of work on the lists; `work` gets them by name and returns the request whose answer is wanted.
async function work(mode, job) {
  const db = await open();
  try {
    return await new Promise((done, fail) => {
      const t = db.transaction(['pictures', 'pixels'], mode);
      const asked = job({ pictures: t.objectStore('pictures'), pixels: t.objectStore('pixels') });
      t.oncomplete = () => done(asked ? asked.result : undefined);
      t.onerror = t.onabort = () => fail(t.error || new Error('The picture could not be saved.'));
    });
  } finally {
    db.close();
  }
}

// ---------- what is loaded ----------

const known = new Map(); // id -> the small record
const thumbs = new Map(); // id -> address of the small picture
const inUse = new Map(); // id -> { urls: [...], bitmaps: bool }: the pictures whose pixels are loaded

const canAddress = typeof URL !== 'undefined' && typeof URL.createObjectURL === 'function'; // not in a service worker
const png = (bytes) => new Blob([bytes], { type: 'image/png' });

function publish() {
  setMyHeroes([...known.values()].sort((a, b) => a.added - b.added).map(pictureHero));
}

function letGo(id) {
  const held = inUse.get(id);
  if (!held) return;
  for (const url of held.urls) URL.revokeObjectURL(url);
  for (const part of PARTS) setImage(`${id}/${part}`, null);
  inUse.delete(id);
}

function note(record) {
  const { thumb, ...small } = record;
  known.set(record.id, small);
  if (canAddress && thumb) {
    if (thumbs.has(record.id)) URL.revokeObjectURL(thumbs.get(record.id));
    thumbs.set(record.id, URL.createObjectURL(png(thumb)));
  }
}

// Reads the list of pictures and makes heroes of them (see cast.js). The pixels of a
// picture are not read yet: usePicture() does that for the one that is wanted.
export async function loadPictures() {
  let records = [];
  try {
    records = (await work('readonly', (s) => s.pictures.getAll())) || [];
  } catch {
    // no database here (a private window, or storage is switched off): no pictures, everything else works
  }
  for (const id of [...known.keys()]) if (!records.some((r) => r.id === id)) forget(id);
  for (const record of records) if (isPictureId(record.id)) note(record);
  publish();
  return [...known.keys()];
}

function forget(id) {
  letGo(id);
  known.delete(id);
  if (thumbs.has(id)) URL.revokeObjectURL(thumbs.get(id));
  thumbs.delete(id);
}

// Forgets everything that was read, so that the next look reads it afresh. For a
// script that does not change pictures itself (the extension's service worker),
// when it hears that another one has.
export function forgetPictures() {
  for (const id of [...known.keys()]) forget(id);
  publish();
}

export const thumbOf = (id) => thumbs.get(id) || '';
export const pictureInfo = (id) => known.get(id) || null;
export const pictureCount = () => known.size;

// Makes sure a picture can be drawn: as SVG (needs addresses), and with `paint` on a
// canvas too (needs the decoded pictures). Does nothing for a drawn hero, and nothing
// twice. In a service worker, where the list was never read, it reads this one
// picture's record as well. Resolves to false when the picture is not on this device.
export async function usePicture(id, { paint = false } = {}) {
  if (!isPictureId(id)) return true;
  const held = inUse.get(id);
  if (held && (held.bitmaps || !paint)) return true;
  let pixels;
  try {
    if (!known.has(id)) {
      const record = await work('readonly', (s) => s.pictures.get(id));
      if (!record) return false;
      note(record);
      publish();
    }
    pixels = await work('readonly', (s) => s.pixels.get(id));
  } catch {
    return false;
  }
  if (!pixels) return false;
  const now = held || { urls: [], bitmaps: false };
  for (const part of PARTS) {
    const entry = {};
    if (canAddress && !held) {
      entry.url = URL.createObjectURL(png(pixels[part]));
      now.urls.push(entry.url);
    }
    if (paint) entry.bitmap = await createImageBitmap(png(pixels[part]));
    setImage(`${id}/${part}`, entry);
  }
  now.bitmaps = now.bitmaps || paint;
  inUse.set(id, now);
  // Only the picture that is shown keeps its pixels in memory.
  for (const other of [...inUse.keys()]) if (other !== id) letGo(other);
  return true;
}

// ---------- reading a file ----------

const canvasOf = (w, h) => (typeof OffscreenCanvas !== 'undefined' ? new OffscreenCanvas(w, h) : Object.assign(document.createElement('canvas'), { width: w, height: h }));

async function decode(file) {
  try {
    return await createImageBitmap(file);
  } catch (first) {
    // Some kinds (an SVG file, for one) only open as an <img>.
    if (typeof Image === 'undefined') throw first;
    const url = URL.createObjectURL(file);
    try {
      const image = new Image();
      image.src = url;
      await image.decode();
      if (!image.naturalWidth || !image.naturalHeight) throw first;
      return image;
    } finally {
      URL.revokeObjectURL(url);
    }
  }
}

// The pixels of a picture file, no bigger than `most` on its longer side. A large
// photo is halved step by step: one big jump would leave it jagged.
async function pixelsOf(file, most = WORK) {
  const image = await decode(file);
  let w = image.naturalWidth || image.width, h = image.naturalHeight || image.height;
  if (!w || !h) throw new Error('empty picture');
  const k = Math.min(1, most / Math.max(w, h));
  const tw = Math.max(1, Math.round(w * k)), th = Math.max(1, Math.round(h * k));
  let source = image;
  let canvas;
  do {
    w = Math.max(tw, Math.ceil(w / 2));
    h = Math.max(th, Math.ceil(h / 2));
    if (k === 1) (w = tw), (h = th);
    canvas = canvasOf(w, h);
    const ctx = canvas.getContext('2d', { willReadFrequently: w === tw && h === th });
    ctx.imageSmoothingEnabled = true;
    ctx.imageSmoothingQuality = 'high';
    ctx.drawImage(source, 0, 0, w, h);
    source = canvas;
  } while (w > tw || h > th);
  if (image.close) image.close();
  return canvas.getContext('2d').getImageData(0, 0, tw, th);
}

async function bytesOf(bitmap, type = 'image/png', quality) {
  const canvas = canvasOf(bitmap.width, bitmap.height);
  canvas.getContext('2d').putImageData(new ImageData(bitmap.data, bitmap.width, bitmap.height), 0, 0);
  const blob = canvas.convertToBlob ? await canvas.convertToBlob({ type, quality }) : await new Promise((done) => canvas.toBlob(done, type, quality));
  return blob.arrayBuffer();
}

const newId = () => 'pic-' + Array.from(crypto.getRandomValues(new Uint8Array(8)), (v) => (v % 36).toString(36)).join('');

async function recordsOf(made, source) {
  const small = { w: made.plain.width, h: made.plain.height, pad: made.pad, color: made.color, stage: made.stage, cut: made.cut, canCut: made.canCut };
  small.thumb = await bytesOf(made.thumb);
  const pixels = { source };
  for (const part of PARTS) pixels[part] = await bytesOf(made[part]);
  return { small, pixels };
}

// Adds one picture file. Resolves to the new hero's id.
// Throws an Error whose `why` is 'full', 'unreadable' or 'storage'.
export async function addPicture(file, name = file && file.name) {
  if (known.size >= MOST) throw Object.assign(new Error('full'), { why: 'full' });
  let seen, made;
  try {
    seen = await pixelsOf(file);
    made = makePicture(seen);
  } catch (cause) {
    throw Object.assign(new Error('unreadable'), { why: 'unreadable', cause });
  }
  // A plain background was found: keep what the picture was made from, so that the
  // person can have it back with its background. The file itself when it is small,
  // otherwise the picture as it was looked at.
  let source = null;
  if (made.canCut) {
    source = file.size <= KEEP_FILE ? { type: file.type || 'image/png', bytes: await file.arrayBuffer() } : { type: 'image/jpeg', bytes: await bytesOf(seen, 'image/jpeg', 0.92) };
  }
  const id = newId();
  const { small, pixels } = await recordsOf(made, source);
  const taken = [...known.values()].map((r) => r.name);
  const record = { id, name: freshName(nameFrom(name), taken), added: Date.now(), focus: null, ...small };
  try {
    await work('readwrite', (s) => {
      s.pixels.put({ id, ...pixels });
      return s.pictures.put(record);
    });
  } catch (cause) {
    throw Object.assign(new Error('storage'), { why: 'storage', cause });
  }
  // Ask the browser not to clear this away by itself when space gets short. Not every browser answers.
  try {
    if (navigator.storage && navigator.storage.persist) navigator.storage.persist().catch(() => {});
  } catch {
    // fine without
  }
  note(record);
  publish();
  return id;
}

// Changes a picture's name, its close-up for small icons (`focus`), or whether its
// plain background is taken away (`cut`). Resolves to the record as it is now.
export async function changePicture(id, { name, focus, cut } = {}) {
  const record = known.get(id);
  if (!record) return null;
  const next = { ...record };
  if (name !== undefined) next.name = tidyName(name) || record.name;
  if (focus !== undefined) next.focus = focus ? tidyFocus(focus) : null;
  let pixels = null;
  if (cut !== undefined && cut !== record.cut && record.canCut) {
    const old = await work('readonly', (s) => s.pixels.get(id));
    if (old && old.source) {
      const made = makePicture(await pixelsOf(new Blob([old.source.bytes], { type: old.source.type })), { cut: cut ? 'auto' : false });
      const fresh = await recordsOf(made, old.source);
      Object.assign(next, fresh.small, { canCut: true });
      pixels = fresh.pixels;
    }
  }
  const thumb = next.thumb || (await work('readonly', (s) => s.pictures.get(id))).thumb;
  await work('readwrite', (s) => {
    if (pixels) s.pixels.put({ id, ...pixels });
    return s.pictures.put({ ...next, thumb });
  });
  if (pixels) letGo(id);
  note({ ...next, thumb: pixels ? thumb : undefined });
  publish();
  return known.get(id);
}

export async function removePicture(id) {
  await work('readwrite', (s) => {
    s.pixels.delete(id);
    return s.pictures.delete(id);
  });
  forget(id);
  publish();
}

// The three pictures of a hero as PNG files, no bigger than `most` on the longer
// side: for the Android app, which draws the hero on the phone's battery icon itself.
export async function exportPicture(id, most = 256) {
  const record = known.get(id);
  const pixels = record && (await work('readonly', (s) => s.pixels.get(id)));
  if (!pixels) return null;
  const k = Math.min(1, most / Math.max(record.w, record.h));
  const out = { k };
  for (const part of PARTS) {
    const image = await createImageBitmap(png(pixels[part]));
    const canvas = canvasOf(Math.max(1, Math.round(image.width * k)), Math.max(1, Math.round(image.height * k)));
    const ctx = canvas.getContext('2d');
    ctx.imageSmoothingQuality = 'high';
    ctx.drawImage(image, 0, 0, canvas.width, canvas.height);
    const blob = canvas.convertToBlob ? await canvas.convertToBlob({ type: 'image/png' }) : await new Promise((done) => canvas.toBlob(done, 'image/png'));
    out[part] = new Uint8Array(await blob.arrayBuffer());
  }
  return out;
}
