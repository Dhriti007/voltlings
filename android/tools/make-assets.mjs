// Writes the artwork the Android app needs, from the extension's own drawing code.
// Run it again whenever heroes change:   node android/tools/make-assets.mjs
//
// Output, in android/app/src/main:
//   assets/heroes.txt                      every hero as vector paths, one frame per mood
//   res/drawable/ic_launcher_foreground.xml   the app icon (Citro looking over a battery)
//   res/drawable/ic_launcher_monochrome.xml   its one-colour version, for themed icons
//
// Frames: 0 plugged in, 1 80%+, 2 50-79%, 3 21-49%, 4 11-20%, 5 10% and under.
//
// heroes.txt has one record per line, fields separated by "|":
//   meta|digit height|digit top                  sizes shared by all digits
//   glyph|character|advance|path
//   bolt|path
//   shape|fill|stroke|width|opacity|x|y|scale|flags|path     numbered 0, 1, 2 ... in order
//   hero|id|name|power|pack|stage|colour|skin|face y
//   frame|0 1 2 3 ...                            shapes of that hero's next frame, back to front
//   peek|0 1 2 3 ...                             the same with lowered arms (only where it differs)
// Flags: u = the outline goes under the fill, k = leave out of the white sticker edge.
//
// A picture that somebody adds in the app is a hero too. The app's page writes a few lines
// of the same kind for it (heroText in app/app.js), and the app keeps them with the picture
// (Pictures.java). Two things are different there. A shape may be a picture file:
//   image|file|opacity|x|y|scale|flags|left|top|width|height|edge file|left|top|width|height
// where the second file is the picture's white sticker edge. And the hero line goes on:
//   hero|...|face y|face x|how much of the box a portrait shows|0 for "no paws"
// This file here has neither.

import { writeFileSync, mkdirSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { HEROES, drawHero, BOLT } from '../../extension/lib/cast.js';
import { buildScene } from '../../extension/lib/scenes.js';
import { INK, place, rrect, stroke } from '../../extension/lib/shapes.js';
import { GLYPHS, GLYPH_META } from '../../extension/lib/digits.js';

const main = join(dirname(fileURLToPath(import.meta.url)), '..', 'app', 'src', 'main');
for (const dir of ['assets', 'res/drawable']) mkdirSync(join(main, dir), { recursive: true });

// The same six frames as the Windows app.
const FRAMES = [
  { mood: 'charging', level: 0.6, charging: true },
  { mood: 'pumped', level: 0.92, charging: false },
  { mood: 'ok', level: 0.65, charging: false },
  { mood: 'ok', level: 0.35, charging: false },
  { mood: 'worried', level: 0.16, charging: false },
  { mood: 'drained', level: 0.05, charging: false },
];

// ---------- heroes.txt ----------

const shapes = [];
const known = new Map();

function numberOf(sh) {
  const [x, y, s] = sh.tf || [0, 0, 1];
  const flags = (sh.under ? 'u' : '') + (sh.noKey ? 'k' : '');
  const line = ['shape', sh.fill || '', sh.stroke || '', sh.stroke ? sh.sw || 1 : '', sh.op ?? '', x, y, s, flags, sh.d].join('|');
  if (!known.has(line)) {
    known.set(line, shapes.length);
    shapes.push(line);
  }
  return known.get(line);
}

const heroes = [];
for (const h of HEROES) {
  heroes.push(['hero', h.id, h.name, h.power, h.pack, h.stage, h.color, h.skin, h.faceY].join('|'));
  const frames = (peek) => FRAMES.map((f) => drawHero(h, { ...f, peek }, { bolt: false }).map(numberOf).join(' '));
  const plain = frames(false);
  const peeking = frames(true);
  for (const f of plain) heroes.push('frame|' + f);
  if (peeking.join() !== plain.join()) for (const f of peeking) heroes.push('peek|' + f);
}

const lines = [
  `meta|${GLYPH_META.digitHeight}|${GLYPH_META.digitTop}`,
  ...Object.entries(GLYPHS).map(([ch, g]) => `glyph|${ch}|${g.adv}|${g.d}`),
  `bolt|${BOLT}`,
  ...shapes,
  ...heroes,
];
if (lines.some((l) => l.includes('\n'))) throw new Error('a path contains a line break');
writeFileSync(join(main, 'assets', 'heroes.txt'), lines.join('\n') + '\n');

// ---------- app icon ----------

// Android cuts its own shape out of a 108 x 108 picture and only promises to show a
// circle 66 across in the middle, so the drawing stays inside that.
const SIZE = 108;
const peek = buildScene({ hero: 'citro', style: 'peek', palette: 'auto' }, { level: 0.8, charging: false });
const k = 62 / peek.w;
const centred = (list) => place(list, (SIZE - peek.w * k) / 2, (SIZE - peek.h * k) / 2 + 1, k);

function vector(list) {
  const path = (sh, part) => {
    const a = [`android:pathData="${sh.d}"`];
    if (sh.fill && part !== 'stroke') a.push(`android:fillColor="${sh.fill}"`);
    if (sh.stroke && part !== 'fill') a.push(`android:strokeColor="${sh.stroke}"`, `android:strokeWidth="${sh.sw || 1}"`, 'android:strokeLineCap="round"', 'android:strokeLineJoin="round"');
    if (sh.op != null && sh.op < 1) a.push(`android:fillAlpha="${sh.op}"`, `android:strokeAlpha="${sh.op}"`);
    return `<path ${a.join(' ')}/>`;
  };
  const body = list.map((sh) => {
    const [x, y, s] = sh.tf || [0, 0, 1];
    const parts = sh.under && sh.fill && sh.stroke ? path(sh, 'stroke') + path(sh, 'fill') : path(sh);
    return `  <group android:translateX="${x}" android:translateY="${y}" android:scaleX="${s}" android:scaleY="${s}">${parts}</group>`;
  });
  return (
    '<?xml version="1.0" encoding="utf-8"?>\n<!-- Made by android/tools/make-assets.mjs from the hero drawings. -->\n' +
    `<vector xmlns:android="http://schemas.android.com/apk/res/android" android:width="${SIZE}dp" android:height="${SIZE}dp" android:viewportWidth="${SIZE}" android:viewportHeight="${SIZE}">\n${body.join('\n')}\n</vector>\n`
  );
}

writeFileSync(join(main, 'res/drawable', 'ic_launcher_foreground.xml'), vector(centred(peek.shapes)));

// One colour: Citro's outline looking over a battery with a bolt on it.
const W = '#FFFFFF';
const mono = [
  { d: 'M57,90 L57,74 C57,57 66,42 80,38 C94,42 103,57 103,74 L103,90 Z', stroke: W, sw: 7 },
  { d: 'M80,38 C82,27 92,22 101,24 C100,34 91,40 80,38 Z', fill: W },
  { d: 'M70,66 L70,72 M90,66 L90,72', stroke: W, sw: 7 },
  stroke(rrect(12, 88, 136, 56, 16), W, 8),
  { d: 'M150,106 L156,106 L156,126 L150,126 Z', fill: W, stroke: W, sw: 4 },
  { d: BOLT, fill: W, stroke: W, sw: 1.5, tf: [80, 116, 2] },
];
writeFileSync(join(main, 'res/drawable', 'ic_launcher_monochrome.xml'), vector(centred(mono)));

const kb = (Buffer.byteLength(lines.join('\n')) / 1024).toFixed(0);
console.log(`${HEROES.length} heroes x ${FRAMES.length} frames, ${shapes.length} different shapes, ${kb} KB; outline colour ${INK}`);
