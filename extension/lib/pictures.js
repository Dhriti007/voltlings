// Any picture as a hero.
//
// A picture that somebody adds becomes the same kind of hero as the drawn ones: it
// sits in the 100 x 100 box, gets a white sticker edge and reacts to the battery.
// A picture cannot change its face, so it shows the mood with small signs instead:
// sparkles when nearly full, a drop of sweat when low, and it loses its colour
// when it is nearly out.
//
// Everything in this file works on plain numbers and plain lists of pixels, so it
// runs the same in a page, in the extension's service worker and in Node. Reading a
// file and saving the result is done by picture-store.js.
//
// A "bitmap" below is { data, width, height }: RGBA bytes, row by row, with the
// alpha not multiplied in. That is what a canvas hands out and takes back.

import { star, inked } from './shapes.js';
import { DROP } from './parts.js';

// Where a picture sits in the hero's box: as big as fits in a square of this size.
export const BOX = { x: 50, y: 51, size: 84 };
// The white sticker edge, in drawing units. The same as `pad` in sticker().
export const EDGE = 5;
// The longest side of a saved picture, in pixels, and of the small one for the hero picker.
export const SIDE = 512;
export const THUMB = 128;
// What small icons show of a picture when its owner has not chosen: all of it.
export const WHOLE = { x: BOX.x, y: BOX.y, size: BOX.size + 2 };

export const isPictureId = (id) => /^pic-[a-z0-9]{6,12}$/.test(String(id));

const clamp = (v, lo = 0, hi = 1) => Math.max(lo, Math.min(hi, v));
const bitmap = (width, height, data = new Uint8ClampedArray(width * height * 4)) => ({ data, width, height });

// ---------- the hero ----------

// The rectangle a picture of w x h pixels takes up in the 100 x 100 box.
export function boxOf(w, h) {
  const k = BOX.size / Math.max(w, h);
  return { x: BOX.x - (w * k) / 2, y: BOX.y - (h * k) / 2, w: w * k, h: h * k };
}

// Keeps a chosen close-up sensible: not smaller than a fifth of the picture, not outside the box.
export function tidyFocus(focus) {
  if (!focus) return { ...WHOLE };
  const size = clamp(Number(focus.size) || WHOLE.size, 18, WHOLE.size);
  return { x: clamp(Number(focus.x) || 0, 0, 100), y: clamp(Number(focus.y) || 0, 0, 100), size };
}

// A hero made of a saved picture. `p` is what picture-store.js keeps about it:
//   { id, name, w, h, pad, color, stage, focus }
// w and h are the picture's size in pixels, and `pad` is how many pixels its white
// edge (a picture of its own) reaches past it on every side.
export function pictureHero(p) {
  const at = boxOf(p.w, p.h);
  const u = at.w / p.w; // drawing units per pixel
  const key = { img: `${p.id}/edge`, x: at.x - p.pad * u, y: at.y - p.pad * u, w: at.w + 2 * p.pad * u, h: at.h + 2 * p.pad * u };
  const focus = tidyFocus(p.focus);
  return {
    id: p.id,
    pack: 'mine',
    name: p.name,
    power: 'Your own picture',
    stage: p.stage,
    color: p.color,
    skin: p.color,
    faceY: focus.y,
    focus,
    paws: false,
    picture: { w: p.w, h: p.h, pad: p.pad },
    draw: ({ mood, icon }) => {
      const shapes = [{ img: `${p.id}/${mood === 'drained' ? 'grey' : 'plain'}`, x: at.x, y: at.y, w: at.w, h: at.h, key }];
      // The signs go in the corners of what is in view: the whole picture, or the close-up of a
      // small icon. Beside a narrow picture they keep a little distance, so they do not cover it.
      const wide = Math.max(at.w, 46), high = Math.max(at.h, 46);
      const view = icon
        ? { x: focus.x - focus.size / 2, y: focus.y - focus.size / 2, w: focus.size, h: focus.size }
        : { x: BOX.x - wide / 2, y: BOX.y - high / 2, w: wide, h: high };
      const k = Math.max(view.w, view.h) / BOX.size;
      const right = view.x + view.w;
      if (mood === 'pumped') {
        shapes.push(inked(star(view.x + 6 * k, view.y + 7 * k, 7.5 * k, 2.6 * k, 4), '#FFE14D', 1.8 * k));
        shapes.push(inked(star(right - 5 * k, view.y + 17 * k, 5 * k, 1.8 * k, 4), '#FFE14D', 1.6 * k));
      }
      if (mood === 'worried') shapes.push({ ...inked(DROP, '#7FD8FF', 2), tf: [+(right - 7 * k).toFixed(2), +(view.y + 10 * k).toFixed(2), +(1.6 * k).toFixed(3)] });
      return shapes;
    },
  };
}

// ---------- a plain background ----------

const far = (d, i, c) => Math.hypot(d[i] - c[0], d[i + 1] - c[1], d[i + 2] - c[2]);

// True when the picture already has see-through parts, like a sticker or a logo.
export function seeThrough(src) {
  const d = src.data;
  let clear = 0;
  for (let i = 3; i < d.length; i += 4) if (d[i] < 250) clear++;
  return clear > (d.length / 4) * 0.005;
}

// The colour around the edge of the picture, when nearly all of the edge has one colour
// (a drawing on white paper, a product on a plain backdrop). Otherwise null.
export function plainBackground(src) {
  const { data, width: w, height: h } = src;
  if (w < 8 || h < 8) return null;
  const ring = [];
  for (let x = 0; x < w; x++) ring.push(x * 4, ((h - 1) * w + x) * 4);
  for (let y = 1; y < h - 1; y++) ring.push(y * w * 4, (y * w + w - 1) * 4);
  // the middle value of each colour, so a few odd pixels do not matter
  const middle = (c) => Uint8Array.from(ring, (i) => data[i + c]).sort()[ring.length >> 1];
  const colour = [middle(0), middle(1), middle(2)];
  let same = 0;
  for (const i of ring) if (far(data, i, colour) <= 40) same++;
  return same >= ring.length * 0.9 ? colour : null;
}

// The pixels around a pixel, up to three away, nearest first.
const NEAR = [];
for (let dy = -3; dy <= 3; dy++) for (let dx = -3; dx <= 3; dx++) if (dx || dy) NEAR.push([dx, dy, dx * dx + dy * dy]);
NEAR.sort((a, b) => a[2] - b[2]);

// Takes a plain background away. It is followed in from the edge of the picture, so
// the same colour inside the subject (the white of an eye, a white shirt behind an
// outline) stays.
//
// At the rim, a pixel is a blend of subject and background. Left as it is, it would
// show as a pale line around the subject on a dark taskbar. So each rim pixel gets the
// colour of the subject next to it, and is made as see-through as it is background.
export function cutOut(src, colour, { clear = 16, solid = 56 } = {}) {
  const { width: w, height: h } = src;
  const out = bitmap(w, h, new Uint8ClampedArray(src.data));
  const d = out.data;
  const n = w * h;
  const dist = new Float32Array(n);
  for (let p = 0, i = 0; p < n; p++, i += 4) dist[p] = far(d, i, colour);

  const gone = new Uint8Array(n);
  const todo = new Int32Array(n);
  let top = 0;
  const visit = (p) => {
    if (gone[p] || dist[p] > solid) return;
    gone[p] = 1;
    todo[top++] = p;
  };
  for (let x = 0; x < w; x++) visit(x), visit(n - w + x);
  for (let y = 0; y < h; y++) visit(y * w), visit(y * w + w - 1);
  while (top) {
    const p = todo[--top];
    const x = p % w;
    if (x > 0) visit(p - 1);
    if (x < w - 1) visit(p + 1);
    if (p >= w) visit(p - w);
    if (p < n - w) visit(p + w);
  }

  // 0 background, 1 background that is not quite its colour, 2 subject touching background, 3 subject
  const kind = new Uint8Array(n);
  for (let p = 0; p < n; p++) {
    if (gone[p]) {
      kind[p] = dist[p] > clear ? 1 : 0;
      continue;
    }
    const x = p % w, up = p >= w, down = p < n - w, left = x > 0, right = x < w - 1;
    const touches =
      (left && gone[p - 1]) || (right && gone[p + 1]) || (up && gone[p - w]) || (down && gone[p + w]) ||
      (left && up && gone[p - w - 1]) || (right && up && gone[p - w + 1]) || (left && down && gone[p + w - 1]) || (right && down && gone[p + w + 1]);
    kind[p] = touches ? 2 : 3;
  }

  for (let p = 0; p < n; p++) {
    const i = p * 4;
    if (kind[p] === 0) d[i + 3] = 0;
    if (kind[p] !== 1 && kind[p] !== 2) continue;
    const x = p % w, y = (p - x) / w;
    let from = -1;
    for (const [dx, dy] of NEAR) {
      const nx = x + dx, ny = y + dy;
      if (nx < 0 || ny < 0 || nx >= w || ny >= h || kind[ny * w + nx] !== 3) continue;
      from = (ny * w + nx) * 4;
      break;
    }
    // `src` is read here, because pixels of `out` may have been changed already
    const fr = from < 0 ? 0 : src.data[from] - colour[0], fg = from < 0 ? 0 : src.data[from + 1] - colour[1], fb = from < 0 ? 0 : src.data[from + 2] - colour[2];
    const length = fr * fr + fg * fg + fb * fb;
    if (from < 0 || length < 900) {
      // No plain subject close by: a shadow or a speck goes, a thin line stays as it is.
      if (kind[p] === 1) d[i + 3] = 0;
      continue;
    }
    const share = clamp(((d[i] - colour[0]) * fr + (d[i + 1] - colour[1]) * fg + (d[i + 2] - colour[2]) * fb) / length);
    d[i] = src.data[from];
    d[i + 1] = src.data[from + 1];
    d[i + 2] = src.data[from + 2];
    d[i + 3] = Math.round(d[i + 3] * share);
  }
  return out;
}

// How much of the picture is left: the share of pixels that can be seen.
export function covered(src) {
  const d = src.data;
  let seen = 0;
  for (let i = 3; i < d.length; i += 4) if (d[i] > 24) seen++;
  return seen / (d.length / 4);
}

// ---------- size and shape ----------

// Cuts the empty space around the subject away. Null when nothing is left.
export function trim(src, least = 12) {
  const { data, width: w, height: h } = src;
  let x0 = w, y0 = h, x1 = -1, y1 = -1;
  for (let y = 0, i = 3; y < h; y++) {
    for (let x = 0; x < w; x++, i += 4) {
      if (data[i] <= least) continue;
      if (x < x0) x0 = x;
      if (x > x1) x1 = x;
      if (y < y0) y0 = y;
      if (y > y1) y1 = y;
    }
  }
  if (x1 < 0) return null;
  if (x0 === 0 && y0 === 0 && x1 === w - 1 && y1 === h - 1) return src;
  const out = bitmap(x1 - x0 + 1, y1 - y0 + 1);
  for (let y = 0; y < out.height; y++) {
    const from = ((y + y0) * w + x0) * 4;
    out.data.set(data.subarray(from, from + out.width * 4), y * out.width * 4);
  }
  return out;
}

// Round corners for a picture that fills its whole rectangle, like a photo. It then
// looks like a small card, not like a cut-off piece.
export function roundOff(src, radius) {
  const { width: w, height: h } = src;
  const r = Math.min(radius, w / 2, h / 2);
  const out = bitmap(w, h, new Uint8ClampedArray(src.data));
  for (let y = 0; y < h; y++) {
    const dy = y < r ? r - y - 0.5 : y >= h - r ? y - (h - r) + 0.5 : 0;
    if (!dy) continue;
    for (let x = 0; x < w; x++) {
      const dx = x < r ? r - x - 0.5 : x >= w - r ? x - (w - r) + 0.5 : 0;
      if (!dx) continue;
      const i = (y * w + x) * 4 + 3;
      out.data[i] = Math.round(out.data[i] * clamp(r - Math.hypot(dx, dy) + 0.5));
    }
  }
  return out;
}

// Makes a picture smaller. Every new pixel is the average of the old ones under it,
// weighted by how see-through they are, so no dark or light rim appears.
export function shrink(src, width, height) {
  if (width >= src.width && height >= src.height) return src;
  const { data, width: w, height: h } = src;
  const row = new Float32Array(width * h * 4); // narrower first, with the alpha multiplied in
  const kx = w / width;
  for (let x = 0; x < width; x++) {
    const from = x * kx, to = from + kx;
    for (let sx = Math.floor(from); sx < Math.min(w, Math.ceil(to)); sx++) {
      const part = (Math.min(to, sx + 1) - Math.max(from, sx)) / kx;
      for (let y = 0; y < h; y++) {
        const i = (y * w + sx) * 4, o = (y * width + x) * 4, a = (data[i + 3] / 255) * part;
        row[o] += data[i] * a;
        row[o + 1] += data[i + 1] * a;
        row[o + 2] += data[i + 2] * a;
        row[o + 3] += a;
      }
    }
  }
  const out = bitmap(width, height);
  const ky = h / height;
  const sum = new Float32Array(4);
  for (let y = 0; y < height; y++) {
    const from = y * ky, to = from + ky;
    for (let x = 0; x < width; x++) {
      sum.fill(0);
      for (let sy = Math.floor(from); sy < Math.min(h, Math.ceil(to)); sy++) {
        const part = (Math.min(to, sy + 1) - Math.max(from, sy)) / ky;
        const i = (sy * width + x) * 4;
        for (let c = 0; c < 4; c++) sum[c] += row[i + c] * part;
      }
      const o = (y * width + x) * 4;
      if (sum[3] > 0.0005) {
        out.data[o] = sum[0] / sum[3];
        out.data[o + 1] = sum[1] / sum[3];
        out.data[o + 2] = sum[2] / sum[3];
        out.data[o + 3] = Math.round(sum[3] * 255);
      }
    }
  }
  return out;
}

// ---------- the white sticker edge ----------

// For every pixel, how far it is to the nearest pixel that is "in", squared.
// (Felzenszwalb and Huttenlocher: one pass down the columns, one along the rows.)
function distances(inside, w, h) {
  const BIG = 1e12;
  const size = Math.max(w, h);
  const f = new Float64Array(size), d = new Float64Array(size), z = new Float64Array(size + 1);
  const v = new Int32Array(size);
  const along = (n) => {
    let k = 0;
    v[0] = 0;
    z[0] = -BIG;
    z[1] = BIG;
    for (let q = 1; q < n; q++) {
      let s;
      for (;;) {
        const p = v[k];
        s = (f[q] + q * q - (f[p] + p * p)) / (2 * q - 2 * p);
        if (s > z[k]) break;
        k--;
      }
      k++;
      v[k] = q;
      z[k] = s;
      z[k + 1] = BIG;
    }
    k = 0;
    for (let q = 0; q < n; q++) {
      while (z[k + 1] < q) k++;
      d[q] = (q - v[k]) * (q - v[k]) + f[v[k]];
    }
  };
  const g = new Float64Array(w * h);
  for (let x = 0; x < w; x++) {
    for (let y = 0; y < h; y++) f[y] = inside[y * w + x] ? 0 : BIG;
    along(h);
    for (let y = 0; y < h; y++) g[y * w + x] = d[y];
  }
  for (let y = 0; y < h; y++) {
    for (let x = 0; x < w; x++) f[x] = g[y * w + x];
    along(w);
    for (let x = 0; x < w; x++) g[y * w + x] = d[x];
  }
  return g;
}

// The picture's shape in white, `reach` pixels wider all round: what shows as the
// sticker's edge when the picture lies on top of it. It is bigger than the picture
// by `pad` pixels on every side.
export function edgeOf(src, reach) {
  const pad = Math.ceil(reach) + 2;
  const w = src.width + 2 * pad, h = src.height + 2 * pad;
  const inside = new Uint8Array(w * h);
  for (let y = 0; y < src.height; y++) {
    for (let x = 0; x < src.width; x++) if (src.data[(y * src.width + x) * 4 + 3] >= 128) inside[(y + pad) * w + x + pad] = 1;
  }
  const dist = distances(inside, w, h);
  const edge = bitmap(w, h);
  for (let p = 0, i = 0; p < w * h; p++, i += 4) {
    const alpha = clamp(reach + 0.5 - Math.sqrt(dist[p]));
    if (alpha <= 0) continue;
    edge.data[i] = edge.data[i + 1] = edge.data[i + 2] = 255;
    edge.data[i + 3] = Math.round(alpha * 255);
  }
  return { edge, pad };
}

// ---------- colours ----------

// The same picture without its colours, for a battery that is nearly out.
export function greyOf(src) {
  const out = bitmap(src.width, src.height, new Uint8ClampedArray(src.data));
  const d = out.data;
  for (let i = 0; i < d.length; i += 4) {
    const light = 0.299 * d[i] + 0.587 * d[i + 1] + 0.114 * d[i + 2];
    d[i] = d[i + 1] = d[i + 2] = Math.round(light * 0.88 + 30); // a little paler too
  }
  return out;
}

const hex = (r, g, b) => '#' + [r, g, b].map((v) => Math.round(clamp(v, 0, 255)).toString(16).padStart(2, '0')).join('').toUpperCase();

function hsl(h, s, l) {
  const a = s * Math.min(l, 1 - l);
  const f = (n) => {
    const k = (n + h / 30) % 12;
    return 255 * (l - a * Math.max(-1, Math.min(k - 3, 9 - k, 1)));
  };
  return hex(f(0), f(8), f(4));
}

function hueOf(r, g, b) {
  const max = Math.max(r, g, b), min = Math.min(r, g, b);
  if (max === min) return 0;
  const d = max - min;
  const h = max === r ? ((g - b) / d) % 6 : max === g ? (b - r) / d + 2 : (r - g) / d + 4;
  return (h * 60 + 360) % 360;
}

// Stage colours of the drawn heroes, with their place on the colour wheel in degrees.
const STAGES = [
  ['#A63A1E', 12], ['#9A6700', 40], ['#5C7C0A', 77], ['#2C6E49', 146], ['#0F766E', 175], ['#0D5C8C', 203], ['#1D3557', 215],
  ['#2251CC', 223], ['#3F37C9', 243], ['#5B3FD9', 251], ['#4A2A6E', 268], ['#9C36B5', 288], ['#C2255C', 339], ['#7B1E3A', 342],
];

// Two colours that go with the picture: its own strongest colour, made bright enough
// to fill a battery with ("Hero's colour"), and for the stage behind it the one of
// the drawn heroes' stage colours that lies nearest to the other side of the colour
// wheel, so the picture stands out and white text can be read on it. A picture
// without colours gets the app's own violet.
export function coloursOf(src) {
  const d = src.data;
  const BINS = 24;
  const weight = new Float64Array(BINS), x = new Float64Array(BINS), y = new Float64Array(BINS);
  const step = Math.max(1, Math.floor(Math.sqrt((d.length / 4) / 40000))) * 4; // some 40 000 pixels are plenty
  for (let i = 0; i < d.length; i += step) {
    const r = d[i], g = d[i + 1], b = d[i + 2];
    const max = Math.max(r, g, b), min = Math.min(r, g, b);
    const strong = ((max - min) / 255) * (d[i + 3] / 255);
    if (strong < 0.12 || max < 40) continue;
    const hue = hueOf(r, g, b);
    const bin = Math.floor(hue / (360 / BINS)) % BINS;
    weight[bin] += strong * strong;
    x[bin] += Math.cos((hue * Math.PI) / 180) * strong * strong;
    y[bin] += Math.sin((hue * Math.PI) / 180) * strong * strong;
  }
  let best = -1;
  // a colour and its two neighbours on the wheel count together
  const around = (b) => weight[(b + BINS - 1) % BINS] + weight[b] + weight[(b + 1) % BINS];
  for (let b = 0; b < BINS; b++) if (weight[b] > 0 && (best < 0 || around(b) > around(best))) best = b;
  if (best < 0) return { color: '#8B5CF6', stage: '#3B2F7F' };
  const hue = ((Math.atan2(y[best], x[best]) * 180) / Math.PI + 360) % 360;
  const apart = (a, b) => Math.abs(((a - b + 540) % 360) - 180);
  const across = (hue + 165) % 360;
  const stage = STAGES.reduce((a, b) => (apart(b[1], across) < apart(a[1], across) ? b : a))[0];
  return { color: hsl(hue, 0.82, 0.56), stage };
}

// ---------- putting it together ----------

function paste(onto, src, left, top) {
  for (let y = 0; y < src.height; y++) {
    for (let x = 0; x < src.width; x++) {
      const i = (y * src.width + x) * 4, o = ((y + top) * onto.width + x + left) * 4;
      const a = src.data[i + 3] / 255, under = (onto.data[o + 3] / 255) * (1 - a), all = a + under;
      if (all <= 0) continue;
      for (let c = 0; c < 3; c++) onto.data[o + c] = (src.data[i + c] * a + onto.data[o + c] * under) / all;
      onto.data[o + 3] = Math.round(all * 255);
    }
  }
}

// The picture on its white edge, small, in a square: what the hero picker shows.
export function thumbOf(plain, edge, pad, side = THUMB) {
  const whole = bitmap(edge.width, edge.height, new Uint8ClampedArray(edge.data));
  paste(whole, plain, pad, pad);
  const k = Math.min(1, side / Math.max(whole.width, whole.height));
  const small = shrink(whole, Math.max(1, Math.round(whole.width * k)), Math.max(1, Math.round(whole.height * k)));
  const out = bitmap(side, side);
  paste(out, small, (side - small.width) >> 1, (side - small.height) >> 1);
  return out;
}

// Turns the pixels of any picture into what a hero needs.
//
// `cut` says what to do with a plain background: 'auto' takes it away when there is
// one, false leaves the picture as it is. The answer says what happened (`cut`) and
// whether there was a choice (`canCut`).
//
// Returns { plain, grey, edge, thumb } as bitmaps, plus pad, color, stage, cut, canCut.
export function makePicture(source, { cut = 'auto', side = SIDE } = {}) {
  let pixels = source;
  let didCut = false;
  const hasHoles = seeThrough(source);
  const colour = hasHoles ? null : plainBackground(source);
  if (colour && cut !== false) {
    const without = cutOut(source, colour);
    // Hardly anything left? Then the "background" was the picture (a white logo on white, an empty page).
    if (covered(without) >= 0.01) {
      pixels = without;
      didCut = true;
    }
  }
  pixels = trim(pixels) || source;
  if (!hasHoles && !didCut) pixels = roundOff(pixels, Math.min(pixels.width, pixels.height) * 0.14);

  const k = Math.min(1, side / Math.max(pixels.width, pixels.height));
  const plain = shrink(pixels, Math.max(1, Math.round(pixels.width * k)), Math.max(1, Math.round(pixels.height * k)));
  const { edge, pad } = edgeOf(plain, (EDGE * Math.max(plain.width, plain.height)) / BOX.size);
  return { plain, grey: greyOf(plain), edge, pad, thumb: thumbOf(plain, edge, pad), ...coloursOf(plain), cut: didCut, canCut: !!colour };
}

const LETTERS = 18; // the longest name
// What cameras, phones and chats call a file: "IMG_20261230_101500", "WhatsApp Image 2026-12-30 at 10.15", "1000000018".
const CODE = /\b(?=[0-9a-f]*\d)[0-9a-f]{8,}\b/gi;
const MADE_UP = /\b(img|image|photo|picture|pic|dscn?|dscf|pxl|mvimg|scan|screen ?shot|whatsapp|wa|fb|signal|received|at|am|pm|edited|copy|unnamed|download|file)\d*\b/gi;

// A name for the hero from the name of its file: "my_dog-2.final.PNG" becomes "My dog 2 final".
// A file name that says nothing gives the fallback.
export function nameFrom(fileName, fallback = 'My picture') {
  const words = String(fileName || '')
    .replace(/\.[a-z0-9]{2,5}$/i, '')
    .replace(/[_\-.|]+/g, ' ')
    .replace(/[\u0000-\u001f<>]/g, '')
    .replace(/\s+/g, ' ')
    .trim();
  const says = words.replace(CODE, '').replace(MADE_UP, '').replace(/[^\p{L}\p{Extended_Pictographic}]/gu, '');
  return (says && tidyName(words)) || fallback;
}

// Two heroes with one name are hard to tell apart: a second "My picture" becomes "My picture 2".
export function freshName(name, taken) {
  const used = new Set(taken);
  let next = name;
  for (let n = 2; used.has(next); n++) {
    const tail = ` ${n}`;
    next = [...name].slice(0, LETTERS - tail.length).join('').trimEnd() + tail;
  }
  return next;
}

// Names are shown in big letters and written into small text files, so: one line, no
// separators, not too long.
export function tidyName(name) {
  const text = String(name || '').replace(/[\u0000-\u001f|<>]/g, ' ').replace(/\s+/g, ' ').trim();
  const short = [...text].slice(0, LETTERS).join('').trim();
  return short ? short[0].toUpperCase() + short.slice(1) : '';
}
