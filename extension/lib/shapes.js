// Tiny vector toolkit shared by every part of the extension.
//
// All art is a flat list of "shapes". A shape is just an SVG path string plus paint:
//   { d, fill, stroke, sw, op, tf: [tx, ty, scale], under, noKey }
// The same list can be turned into SVG markup (popup), painted on a canvas
// (toolbar icon, drawn in the service worker) or rebuilt with DOM calls
// (the floating widget on web pages). No images, no fonts, no clipping needed.

import { GLYPHS, GLYPH_META } from './digits.js';

export const INK = '#1F1B2E';

const n = (v) => +(+v).toFixed(2);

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
  return shapes.map((sh) => {
    const [a, b, c] = sh.tf || [0, 0, 1];
    return { ...sh, tf: [n(tx + s * a), n(ty + s * b), +(s * c).toFixed(4)] };
  });
}

// Die-cut sticker look: a white keyline under the whole drawing, so the art
// stays readable on any background (dark stage, any web page).
export function sticker(shapes, pad = 5, color = '#FFFFFF') {
  const key = shapes
    .filter((sh) => !sh.noKey)
    .map((sh) => {
      const s = sh.tf ? sh.tf[2] : 1;
      const out = { d: sh.d, stroke: color, sw: (sh.stroke ? sh.sw || 0 : 0) + (2 * pad) / s };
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

function pathTag(sh) {
  let a = `d="${sh.d}" fill="${sh.fill || 'none'}"`;
  if (sh.stroke) a += ` stroke="${sh.stroke}" stroke-width="${n(sh.sw || 1)}"`;
  if (sh.op != null && sh.op < 1) a += ` opacity="${sh.op}"`;
  if (sh.tf) a += ` transform="translate(${sh.tf[0]} ${sh.tf[1]}) scale(${sh.tf[2]})"`;
  if (sh.under) a += ' paint-order="stroke"';
  return `<path ${a}/>`;
}

const esc = (s) => String(s).replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));

export function toSVG(scene, { label, className } = {}) {
  const a11y = label ? `role="img" aria-label="${esc(label)}"` : 'aria-hidden="true"';
  const cls = className ? ` class="${className}"` : '';
  return (
    `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${scene.w} ${scene.h}"${cls} ${a11y} ` +
    `stroke-linecap="round" stroke-linejoin="round">${scene.shapes.map(pathTag).join('')}</svg>`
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
    if (sh.tf) {
      ctx.translate(sh.tf[0], sh.tf[1]);
      ctx.scale(sh.tf[2], sh.tf[2]);
    }
    ctx.globalAlpha = sh.op ?? 1;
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
