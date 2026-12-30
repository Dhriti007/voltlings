// Renders the artwork the Windows app needs from the extension's own drawing code.
// Run it again whenever heroes change:   node windows/tools/make-assets.mjs
// Needs rsvg-convert (librsvg) and ImageMagick's "convert" on the PATH.
//
// Output, in windows/assets:
//   faces.png        tray faces, 64 px cells, one row per hero, one column per frame
//   body_<id>.png    full-body stickers, 200 px cells, one column per frame
//   faces_peek.png, body_<id>_peek.png
//                    the same for the few heroes that stand differently when they look over a
//                    battery (raised arms come down); one row per such hero in faces_peek.png
//   digits.png       0-9 and % with an ink outline, 140 x 120 px cells
//   heroes.txt       id|name|power|pack|stage colour|signature colour|skin colour|height of the
//                    face in the hero's 100 x 100 box|row in faces_peek.png, or -1
//   digits.txt       spacing numbers for the digits
// and windows/voltlings.ico, the app icon.
//
// Frames: 0 plugged in, 1 80%+, 2 50-79%, 3 21-49%, 4 11-20%, 5 10% and under.

import { writeFileSync, mkdirSync, rmSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { HEROES, drawHero } from '../../extension/lib/cast.js';
import { buildScene, iconScene } from '../../extension/lib/scenes.js';
import { INK, place, sticker, fill, rrect, toSVG } from '../../extension/lib/shapes.js';
import { GLYPHS, GLYPH_META } from '../../extension/lib/digits.js';

const here = dirname(fileURLToPath(import.meta.url));
const assets = join(here, '..', 'assets');
const tmp = join(here, '.tmp');
mkdirSync(assets, { recursive: true });
mkdirSync(tmp, { recursive: true });

export const FRAMES = [
  { mood: 'charging', level: 0.6, charging: true },
  { mood: 'pumped', level: 0.92, charging: false },
  { mood: 'ok', level: 0.65, charging: false },
  { mood: 'ok', level: 0.35, charging: false },
  { mood: 'worried', level: 0.16, charging: false },
  { mood: 'drained', level: 0.05, charging: false },
];

// One clipped cell inside a bigger sheet.
const cell = (x, y, size, scene, height = size) =>
  toSVG(scene).replace('<svg xmlns="http://www.w3.org/2000/svg"', `<svg x="${x}" y="${y}" width="${size}" height="${height}"`);

function render(name, width, height, cells) {
  const svg = join(tmp, name + '.svg');
  writeFileSync(svg, `<svg xmlns="http://www.w3.org/2000/svg" width="${width}" height="${height}" viewBox="0 0 ${width} ${height}">${cells.join('')}</svg>`);
  execFileSync('rsvg-convert', ['-w', String(width), '-h', String(height), svg, '-o', join(assets, name + '.png')]);
}

// The heroes whose drawing changes when they look over a battery.
const peeking = (f) => ({ ...f, peek: true });
const same = (a, b) => JSON.stringify(a) === JSON.stringify(b);
export const PEEKERS = HEROES.filter((h) => FRAMES.some((f) => !same(drawHero(h, f), drawHero(h, peeking(f)))));

// ---- tray faces: zoomed on the face, room left underneath for the level bar ----
// (The bolt of a charging battery is not in these pictures. The app draws it on top of whatever
// battery shape it shows.)
const FACE = 64;
const ZOOM = 1.38;
const faceScene = (hero, state) => ({ w: 100, h: 100, shapes: place(drawHero(hero, state, { bolt: false }), 50 - ZOOM * 50, 38 - ZOOM * hero.faceY, ZOOM) });
const faces = (name, heroes, pose) => render(name, FACE * FRAMES.length, FACE * heroes.length,
  heroes.flatMap((h, r) => FRAMES.map((f, c) => cell(c * FACE, r * FACE, FACE, faceScene(h, pose(f))))));
faces('faces', HEROES, (f) => f);
faces('faces_peek', PEEKERS, peeking);

// ---- full-body stickers, with a little margin so the white edge is never cut ----
const BODY = 200;
const body = (name, h, pose) => render(name, BODY * FRAMES.length, BODY,
  FRAMES.map((f, c) => cell(c * BODY, 0, BODY, { w: 112, h: 112, shapes: place(sticker(drawHero(h, pose(f))), 6, 6, 1) })));
for (const h of HEROES) body('body_' + h.id, h, (f) => f);
for (const h of PEEKERS) body('body_' + h.id + '_peek', h, peeking);

// ---- digits: white with an ink outline, 4 px per drawing unit ----
const DIGIT_HEIGHT = 22; // drawing units, the size used inside the battery
const s = DIGIT_HEIGHT / GLYPH_META.digitHeight;
const chars = '0123456789%';
const ORIGIN_X = 3, BASELINE_Y = 25, CELL_W = 35, CELL_H = 30, PX = 4;
render('digits', CELL_W * PX * chars.length, CELL_H * PX,
  [...chars].map((ch, i) => cell(i * CELL_W * PX, 0, CELL_W * PX,
    { w: CELL_W, h: CELL_H, shapes: [{ d: GLYPHS[ch].d, fill: '#FFFFFF', stroke: INK, sw: 5 / s, under: true, tf: [ORIGIN_X, BASELINE_Y, +s.toFixed(4)] }] }, CELL_H * PX)));
const baselineOffset = (GLYPH_META.digitTop * s) / 2 - ((GLYPH_META.digitHeight - GLYPH_META.digitTop) * s) / 2;
writeFileSync(join(assets, 'digits.txt'),
  [`cell ${CELL_W} ${CELL_H} ${ORIGIN_X} ${BASELINE_Y} ${PX}`, `tracking ${(2 * s).toFixed(3)}`, `baseline ${baselineOffset.toFixed(3)}`,
    ...[...chars].map((ch) => `${ch} ${(GLYPHS[ch].adv * s).toFixed(3)}`)].join('\n') + '\n');

// ---- hero list ----
writeFileSync(join(assets, 'heroes.txt'), HEROES.map((h) => [h.id, h.name, h.power, h.pack, h.stage, h.color, h.skin, h.faceY, PEEKERS.indexOf(h)].join('|')).join('\n') + '\n');

// ---- app icon ----
const battery = { level: 0.8, charging: false };
const face = iconScene({ hero: 'citro', palette: 'auto' }, battery);
const peek = buildScene({ hero: 'citro', style: 'peek', palette: 'auto' }, battery);
const k = 104 / peek.w;
const tile = { w: 128, h: 128, shapes: [fill(rrect(6, 6, 116, 116, 28), '#5B3FD9'), ...place(peek.shapes, (128 - peek.w * k) / 2, (128 - peek.h * k) / 2 + 1, k)] };
const pngs = [[16, face], [32, face], [48, tile], [256, tile]].map(([size, scene]) => {
  const svg = join(tmp, `icon${size}.svg`), png = join(tmp, `icon${size}.png`);
  writeFileSync(svg, toSVG(scene));
  execFileSync('rsvg-convert', ['-w', String(size), '-h', String(size), svg, '-o', png]);
  return png;
});
execFileSync('convert', [...pngs, join(here, '..', 'voltlings.ico')]);

rmSync(tmp, { recursive: true, force: true });
console.log(`${HEROES.length} heroes x ${FRAMES.length} frames written to windows/assets`);
