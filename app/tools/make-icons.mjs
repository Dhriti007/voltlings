// Draws the phone app's home-screen icons from the extension's own drawing code.
// Run it again if the icon hero or its colours change:   node app/tools/make-icons.mjs
// Needs rsvg-convert (librsvg) on the PATH.
//
// It also draws store/edge-logo-300x300.png, the square logo that the Microsoft
// Edge Add-ons store asks for (see store/listing.md).
//
// Output, in app/icons:
//   icon-192.png, icon-512.png   the rounded tile, see-through corners
//   maskable-512.png             the same picture on a full square, kept inside the
//                                middle "safe zone", because Android cuts its own
//                                shape (circle, squircle, ...) out of it
//   apple-touch-icon.png         180 px, full square; iPhones round the corners
//                                themselves and turn see-through pixels black

import { writeFileSync, mkdirSync, rmSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { buildScene } from '../../extension/lib/scenes.js';
import { place, fill, rrect, toSVG } from '../../extension/lib/shapes.js';

const here = dirname(fileURLToPath(import.meta.url));
const icons = join(here, '..', 'icons');
const tmp = join(here, '.tmp');
mkdirSync(icons, { recursive: true });
mkdirSync(tmp, { recursive: true });

const STAGE = '#5B3FD9';
// Citro peeking over a battery at 80%, the same picture as the extension's icon.
const peek = buildScene({ hero: 'citro', style: 'peek', palette: 'auto' }, { level: 0.8, charging: false });

// The picture centred in a 128 x 128 box, `width` units wide.
function centred(width) {
  const k = width / peek.w;
  return place(peek.shapes, (128 - peek.w * k) / 2, (128 - peek.h * k) / 2 + 1, k);
}

const tile = { w: 128, h: 128, shapes: [fill(rrect(6, 6, 116, 116, 28), STAGE), ...centred(104)] };
const square = (width) => ({ w: 128, h: 128, shapes: [fill(rrect(0, 0, 128, 128, 0), STAGE), ...centred(width)] });

function render(name, size, scene, folder = icons) {
  const svg = join(tmp, name + '.svg');
  writeFileSync(svg, toSVG(scene));
  execFileSync('rsvg-convert', ['-w', String(size), '-h', String(size), svg, '-o', join(folder, name + '.png')]);
}

render('icon-192', 192, tile);
render('icon-512', 512, tile);
render('maskable-512', 512, square(78)); // safe zone: a circle 80% of the width
render('apple-touch-icon', 180, square(96));
render('edge-logo-300x300', 300, square(104), join(here, '..', '..', 'store'));

rmSync(tmp, { recursive: true, force: true });
console.log('4 icons written to app/icons, and the Edge store logo to store/');
