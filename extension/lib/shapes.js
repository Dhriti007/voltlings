// Tiny vector toolkit shared by every part of the extension.
//
// All art is a flat list of "shapes". A shape is just an SVG path string plus paint:
//   { d, fill, stroke, sw, op, tf: [tx, ty, scale], under, noKey }
// The same list can be turned into SVG markup (popup), painted on a canvas
// (toolbar icon, drawn in the service worker) or rebuilt with DOM calls
// (the floating widget on web pages). No fonts needed.
//
// A shape can be cut off at an outline: { ..., clip: d, ctf: [tx, ty, scale] }. Only the part
// of it inside the outline `clip` is drawn, and `ctf` says where that outline is. The small
// icons use this to put a face into a ring. (The widget on web pages is never given one.)
//
// The drawn heroes need no images either. A picture that somebody added themselves
// (see pictures.js) is the one exception. It is a shape of its own kind, a rectangle
// with an image in it:
//   { img, x, y, w, h, op, tf, noKey, key: { img, x, y, w, h } }
// `img` is only a name. The pixels are kept in a list beside the drawings (setImage
// below), so a drawing stays plain data that can be saved, compared and passed on.
// `key` is the picture's white sticker edge, an image of its own.

import { GLYPHS, GLYPH_META } from './digits.js';

export const INK = '#1F1B2E';

const n = (v) => +(+v).toFixed(2);

// ---------- pictures ----------

// name -> { url, bitmap }. SVG needs the address, a canvas needs the decoded picture;
// a script only loads what it draws with. A picture that is not there (yet) is left
// out of the drawing, and nothing else goes wrong.
const IMAGES = new Map();

export const getImage = (name) => IMAGES.get(name);

export function setImage(name, entry) {
  if (entry) IMAGES.set(name, { ...IMAGES.get(name), ...entry });
  else IMAGES.delete(name);
}

export const hasImages = (scene) => scene.shapes.some((sh) => sh.img);

// ---------- path builders ----------

export function ell(cx, cy, rx, ry = rx) {
  return `M${n(cx - rx)},${n(cy)}a${n(rx)},${n(ry)} 0 1,0 ${n(2 * rx)},0a${n(rx)},${n(ry)} 0 1,0 ${n(-2 * rx)},0Z`;
}

export const circ = (cx, cy, r) => ell(cx, cy, r, r);

export function rrect(x, y, w, h, r = 0) {
  r = Math.max(0, Math.min(r, w / 2, h / 2));
  if (!r) return `M${n(x)},${n(y)}h${n(w)}v${n(h)}h${n(-w)}Z`;
  const a = `a${n(r)},${n(r)} 0 0 1`;
  return (
    `M${n(x + r)},${n(y)}h${n(w - 2 * r)}${a} ${n(r)},${n(r)}v${n(h - 2 * r)}${a} ${n(-r)},${n(r)}` +
    `h${n(-(w - 2 * r))}${a} ${n(-r)},${n(-r)}v${n(-(h - 2 * r))}${a} ${n(r)},${n(-r)}Z`
  );
}

// Star / burst polygon. `rot` is in degrees, -90 puts the first point straight up.
export function star(cx, cy, outer, inner, points, rot = -90) {
  let d = '';
  for (let i = 0; i < points * 2; i++) {
    const r = i % 2 ? inner : outer;
    const a = ((rot + (i * 180) / points) * Math.PI) / 180;
    d += `${i ? 'L' : 'M'}${n(cx + r * Math.cos(a))},${n(cy + r * Math.sin(a))}`;
  }
  return d + 'Z';
}

// Open arc, angles in degrees measured clockwise from 12 o'clock.
export function arc(cx, cy, r, from, to) {
  const pt = (deg) => {
    const a = ((deg - 90) * Math.PI) / 180;
    return [n(cx + r * Math.cos(a)), n(cy + r * Math.sin(a))];
  };
  const sweep = to - from;
  if (sweep >= 359.9) {
    const [x1, y1] = pt(from);
    const [x2, y2] = pt(from + 180);
    return `M${x1},${y1}A${n(r)},${n(r)} 0 1 1 ${x2},${y2}A${n(r)},${n(r)} 0 1 1 ${x1},${y1}`;
  }
  const [x1, y1] = pt(from);
  const [x2, y2] = pt(to);
  return `M${x1},${y1}A${n(r)},${n(r)} 0 ${sweep > 180 ? 1 : 0} 1 ${x2},${y2}`;
}

// ---------- shape constructors ----------

export const fill = (d, color, extra) => ({ d, fill: color, ...extra });
export const inked = (d, color, sw = 3.5, extra) => ({ d, fill: color, stroke: INK, sw, ...extra });
export const stroke = (d, color = INK, sw = 3, extra) => ({ d, stroke: color, sw, ...extra });

// Move / scale a group of shapes. Transforms compose, so groups can nest.
export function place(shapes, tx, ty, s = 1) {
  const moved = ([a, b, c] = [0, 0, 1]) => [n(tx + s * a), n(ty + s * b), +(s * c).toFixed(4)];
  return shapes.map((sh) => (sh.clip ? { ...sh, tf: moved(sh.tf), ctf: moved(sh.ctf) } : { ...sh, tf: moved(sh.tf) }));
}

// Cut a group of shapes off at an outline (a path, in the same coordinates as the group).
export const clipped = (shapes, d) => shapes.map((sh) => ({ ...sh, clip: d, ctf: [0, 0, 1] }));

// Die-cut sticker look: a white keyline under the whole drawing, so the art
// stays readable on any background (dark stage, any web page).
export function sticker(shapes, pad = 5, color = '#FFFFFF') {
  const key = shapes
    .filter((sh) => !sh.noKey && (!sh.img || sh.key))
    .map((sh) => {
      const cut = sh.clip ? { clip: sh.clip, ctf: sh.ctf } : null;
      // A picture cannot be made wider like an outline can. It brings its own white edge.
      if (sh.img) return sh.tf ? { ...sh.key, tf: sh.tf, ...cut } : { ...sh.key, ...cut };
      const s = sh.tf ? sh.tf[2] : 1;
      const out = { d: sh.d, stroke: color, sw: (sh.stroke ? sh.sw || 0 : 0) + (2 * pad) / s, ...cut };
      if (sh.fill) out.fill = color;
      if (sh.tf) out.tf = sh.tf;
      return out;
    });
  return [...key, ...shapes];
}

// ---------- numbers drawn as outlines ----------

// Text made of digit outlines, centred on (cx, cy). `height` is the digit height.
export function numberShapes(text, cx, cy, height, { color = '#FFFFFF', outline = INK, outlineWidth = 0 } = {}) {
  const s = height / GLYPH_META.digitHeight;
  const chars = [...String(text)].filter((ch) => GLYPHS[ch]);
  const tracking = 2;
  const width = chars.reduce((w, ch) => w + GLYPHS[ch].adv + tracking, -tracking) * s;
  let x = cx - width / 2;
  const baseline = cy + (GLYPH_META.digitTop * s) / 2 - ((GLYPH_META.digitHeight - GLYPH_META.digitTop) * s) / 2;
  return chars.map((ch) => {
    const sh = { d: GLYPHS[ch].d, fill: color, tf: [n(x), n(baseline), +s.toFixed(4)] };
    if (outlineWidth) Object.assign(sh, { stroke: outline, sw: outlineWidth / s, under: true });
    x += (GLYPHS[ch].adv + tracking) * s;
    return sh;
  });
}

// ---------- colour ----------

const hex = (c) => [1, 3, 5].map((i) => parseInt(c.slice(i, i + 2), 16));

export function mix(a, b, t) {
  const A = hex(a);
  const B = hex(b);
  const k = Math.max(0, Math.min(1, t));
  return '#' + A.map((v, i) => Math.round(v + (B[i] - v) * k).toString(16).padStart(2, '0')).join('');
}

// Pick dark or light text for a background colour.
export function textOn(bg) {
  const [r, g, b] = hex(bg).map((v) => {
    const c = v / 255;
    return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4;
  });
  return 0.2126 * r + 0.7152 * g + 0.0722 * b > 0.36 ? INK : '#FFFFFF';
}

// ---------- renderers ----------

const esc = (s) => String(s).replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));

function pathTag(sh) {
  if (sh.img) return imageTag(sh);
  let a = `d="${sh.d}" fill="${sh.fill || 'none'}"`;
  if (sh.stroke) a += ` stroke="${sh.stroke}" stroke-width="${n(sh.sw || 1)}"`;
  if (sh.op != null && sh.op < 1) a += ` opacity="${sh.op}"`;
  if (sh.tf) a += ` transform="translate(${sh.tf[0]} ${sh.tf[1]}) scale(${sh.tf[2]})"`;
  if (sh.under) a += ' paint-order="stroke"';
  return `<path ${a}/>`;
}

function imageTag(sh) {
  const image = IMAGES.get(sh.img);
  if (!image || !image.url) return '';
  let a = `href="${esc(image.url)}" x="${n(sh.x)}" y="${n(sh.y)}" width="${n(sh.w)}" height="${n(sh.h)}" preserveAspectRatio="none"`;
  if (sh.op != null && sh.op < 1) a += ` opacity="${sh.op}"`;
  if (sh.tf) a += ` transform="translate(${sh.tf[0]} ${sh.tf[1]}) scale(${sh.tf[2]})"`;
  return `<image ${a}/>`;
}

// Outlines that shapes are cut off at need a name inside an SVG. Several drawings can be on one
// page, so every name is used once only.
let cuts = 0;

export function toSVG(scene, { label, className } = {}) {
  const a11y = label ? `role="img" aria-label="${esc(label)}"` : 'aria-hidden="true"';
  const cls = className ? ` class="${className}"` : '';
  const names = new Map();
  let defs = '';
  const body = scene.shapes
    .map((sh) => {
      const tag = pathTag(sh);
      if (!sh.clip || !tag) return tag;
      const [x, y, k] = sh.ctf || [0, 0, 1];
      const key = `${sh.clip}|${x}|${y}|${k}`;
      if (!names.has(key)) {
        names.set(key, `vl-cut-${++cuts}`);
        defs += `<clipPath id="${names.get(key)}"><path d="${sh.clip}" transform="translate(${x} ${y}) scale(${k})"/></clipPath>`;
      }
      return `<g clip-path="url(#${names.get(key)})">${tag}</g>`;
    })
    .join('');
  return (
    `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${scene.w} ${scene.h}"${cls} ${a11y} ` +
    `stroke-linecap="round" stroke-linejoin="round">${defs ? `<defs>${defs}</defs>` : ''}${body}</svg>`
  );
}

// Paint a scene on a 2D canvas context (works with OffscreenCanvas in a service worker).
export function paint(ctx, scene, scale = 1) {
  ctx.save();
  ctx.scale(scale, scale);
  ctx.lineCap = 'round';
  ctx.lineJoin = 'round';
  for (const sh of scene.shapes) {
    ctx.save();
    if (sh.clip) {
      // the outline has its own place: go there, cut, and come back
      const [x, y, k] = sh.ctf || [0, 0, 1];
      ctx.translate(x, y);
      ctx.scale(k, k);
      ctx.clip(new Path2D(sh.clip));
      ctx.scale(1 / k, 1 / k);
      ctx.translate(-x, -y);
    }
    if (sh.tf) {
      ctx.translate(sh.tf[0], sh.tf[1]);
      ctx.scale(sh.tf[2], sh.tf[2]);
    }
    ctx.globalAlpha = sh.op ?? 1;
    if (sh.img) {
      const image = IMAGES.get(sh.img);
      if (image && image.bitmap) ctx.drawImage(image.bitmap, sh.x, sh.y, sh.w, sh.h);
      ctx.restore();
      continue;
    }
    const p = new Path2D(sh.d);
    const doFill = () => {
      if (sh.fill) {
        ctx.fillStyle = sh.fill;
        ctx.fill(p);
      }
    };
    const doStroke = () => {
      if (sh.stroke) {
        ctx.strokeStyle = sh.stroke;
        ctx.lineWidth = sh.sw || 1;
        ctx.stroke(p);
      }
    };
    if (sh.under) {
      doStroke();
      doFill();
    } else {
      doFill();
      doStroke();
    }
    ctx.restore();
  }
  ctx.restore();
}
