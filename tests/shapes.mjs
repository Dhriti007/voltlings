// Checks that every battery shape shows as itself on the small icons too: the toolbar icon
// of the extension, the tab icon of the phone app and the icons on the website.
//
//   node tests/shapes.mjs
//
// Needs nothing but Node. A drawing is a list of shapes (see extension/lib/shapes.js), so
// these checks read the lists. What the lists look like once they are painted is checked by
// eye, and on real machines by the build (see .github/workflows).

import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { INK, place, clipped, sticker, circ, fill, toSVG, paint } from '../extension/lib/shapes.js';
import { HEROES, heroById, setMyHeroes } from '../extension/lib/cast.js';
import { pictureHero } from '../extension/lib/pictures.js';
import { STYLES, LEVEL_COLORS, buildScene, iconScene, iconFrame, portrait } from '../extension/lib/scenes.js';

const at = (level, charging = false) => ({ level, charging });
const icon = (style, battery, { bar = false, hero = 'citro', palette = 'auto' } = {}) => iconScene({ hero, style, palette }, battery, { bar });
const same = (a, b) => JSON.stringify(a) === JSON.stringify(b);
const TRACK = '#ECEAF4', EMPTY = '#5A5468';

// The sweep of an arc made by shapes.js, read back from its path: degrees clockwise from the top.
function sweep(d) {
  const m = d.match(/^M([-\d.]+),([-\d.]+)A([\d.]+),[\d.]+ 0 ([01]) 1 ([-\d.]+),([-\d.]+)$/);
  if (!m) return 360; // a whole ring is two half arcs
  const angle = (x, y) => (Math.atan2(y - 50, x - 50) * 180) / Math.PI + 90;
  let turn = angle(+m[5], +m[6]) - angle(+m[1], +m[2]);
  while (turn < 0) turn += 360;
  return turn;
}

test('there are four battery shapes, and each has a small icon of its own', () => {
  assert.deepEqual(STYLES.map((s) => s.id), ['sidekick', 'peek', 'halo', 'health']);
  for (const bar of [false, true]) {
    for (const battery of [at(0.64), at(1), at(0.08), at(0.37, true)]) {
      const icons = STYLES.map((s) => icon(s.id, battery, { bar }));
      for (const scene of icons) assert.deepEqual([scene.w, scene.h], [100, 100]);
      for (let a = 0; a < icons.length; a++) {
        for (let b = a + 1; b < icons.length; b++) {
          assert.ok(!same(icons[a].shapes, icons[b].shapes), `${STYLES[a].id} and ${STYLES[b].id} are the same icon (bar ${bar}, ${battery.level})`);
        }
      }
    }
  }
});

test('Sidekick is the icon it always was', () => {
  const face = icon('sidekick', at(0.5)).shapes;
  assert.equal(face[0].tf[2], 1.62, 'the face fills the icon');
  assert.ok(!face.some((sh) => sh.clip), 'nothing is cut off');
  assert.ok(same(face, icon(undefined, at(0.5)).shapes), 'no shape chosen: Sidekick');
  assert.ok(same(face, icon('ring of fire', at(0.5)).shapes), 'a shape that is not known: Sidekick');
  assert.ok(same(face, icon('constructor', at(0.5)).shapes) && same(face, icon('__proto__', at(0.5)).shapes), 'and no name of JavaScript itself is taken for a shape');
  const bar = icon('sidekick', at(0.5), { bar: true }).shapes;
  assert.deepEqual(bar.slice(-3).map((sh) => sh.fill), [INK, '#FFFFFF', LEVEL_COLORS.warn], 'with a level bar underneath when the number is not on the icon');
  assert.equal(buildScene({ hero: 'citro', style: 'constructor', palette: 'auto' }, at(0.5)).w, 248, 'the big picture falls back the same way');
});

test('Halo: the face in a ring that empties clockwise', () => {
  for (const bar of [false, true]) {
    const shapes = icon('halo', at(0.25), { bar }).shapes;
    const rings = shapes.filter((sh) => sh.stroke && !sh.fill && /A42,42/.test(sh.d));
    assert.deepEqual(rings.map((sh) => sh.stroke), [INK, TRACK, LEVEL_COLORS.warn], 'ink, the empty track, and the part that is full');
    assert.equal(sweep(rings[1].d), 360);
    assert.ok(Math.abs(sweep(rings[2].d) - 90) < 0.5, `a quarter full is a quarter of the ring: ${sweep(rings[2].d)}`);
    assert.ok(rings[2].d.startsWith('M50,8A'), 'from the top');
    // the hero is inside the ring and nowhere else
    const hero = shapes.filter((sh) => sh.clip);
    assert.ok(hero.length > 5 && hero.every((sh) => sh.clip === circ(50, 50, 35)), 'the hero is cut off at the inside of the ring');
    assert.ok(shapes.indexOf(rings[0]) > shapes.indexOf(hero[hero.length - 1]), 'the ring is drawn over the cut');
    assert.equal(shapes[0].fill, heroById('citro').stage, 'on the hero\'s own stage colour');
  }
  const full = (level) => icon('halo', at(level)).shapes.filter((sh) => sh.stroke && !sh.fill && /A42,42/.test(sh.d))[2];
  assert.equal(sweep(full(1).d), 360);
  assert.ok(Math.abs(sweep(full(0.75).d) - 270) < 0.5);
  assert.ok(Math.abs(sweep(full(0.01).d) - 10) < 0.5, 'a little is still to be seen');
  assert.equal(full(0), undefined, 'empty: only the track');
  assert.equal(full(0.08).stroke, LEVEL_COLORS.low, 'low is red');
});

test('Health bar: five blocks that count the charge, under the face or over it', () => {
  const blocks = (level, bar) => {
    const shapes = icon('health', at(level), { bar }).shapes;
    const strip = shapes.find((sh) => sh.fill === INK && /^M9,(0|75)h82/.test(sh.d));
    assert.ok(strip, 'the strip');
    return {
      top: /^M9,0h/.test(strip.d),
      empty: shapes.filter((sh) => sh.fill === EMPTY),
      full: shapes.filter((sh) => /^M[\d.]+,[\d.]+h/.test(sh.d) && [LEVEL_COLORS.good, LEVEL_COLORS.warn, LEVEL_COLORS.low].includes(sh.fill) && shapes.indexOf(sh) > shapes.indexOf(strip)),
    };
  };
  for (const [level, want] of [[1, 5], [0.8, 4], [0.6, 3], [0.41, 3], [0.4, 2], [0.2, 1], [0.03, 1], [0, 0]]) {
    for (const bar of [false, true]) {
      const got = blocks(level, bar);
      assert.equal(got.empty.length, 5, 'five blocks');
      assert.equal(got.full.length, want, `${level * 100}%: ${want} blocks have colour (bar ${bar})`);
      assert.equal(got.top, !bar, bar ? 'under the face when nothing else is on the icon' : 'over the head when the number covers the icon\'s lower half');
    }
  }
  // 2 pixels of block and 1 of gap at 16 pixels, on whole pixels
  const xs = blocks(1, true).empty.map((sh) => Number(sh.d.match(/^M([\d.]+),/)[1]) / 6.25);
  assert.deepEqual(xs, [1.4, 4.4, 7.4, 10.4, 13.4], 'each block starts 0.4 pixels in from a whole pixel, which is its round corner');
  // the face makes room: its hair may go behind the blocks, but a picture starts below them
  const face = (hero, bar) => icon('health', at(0.5), { bar, hero }).shapes[0].tf;
  assert.equal(face('citro', false)[1] - face('citro', true)[1], 10);
});

test('Peekaboo: the face looks over a small battery', () => {
  const shapes = icon('peek', at(0.5), { bar: true }).shapes;
  const body = shapes.find((sh) => sh.fill === '#FFFFFF' && sh.stroke === INK && sh.sw === 7);
  assert.ok(body, 'the battery');
  const after = shapes.slice(shapes.indexOf(body) + 1);
  assert.equal(after[0].fill, LEVEL_COLORS.warn, 'with its charge in it');
  assert.deepEqual(after.slice(1).map((sh) => sh.fill), [heroById('citro').skin, heroById('citro').skin], 'and two paws on its edge');
  assert.ok(same(shapes, icon('peek', at(0.5), { bar: false }).shapes), 'the same with the number on the icon: the number sits on the battery');
  assert.equal(icon('peek', at(0), { bar: true }).shapes.filter((sh) => sh.fill === LEVEL_COLORS.low).length, 0, 'empty: no charge in it');
});

test('a hero that is charging has its bolt on every icon, clear of the blocks', () => {
  for (const style of STYLES) {
    for (const bar of [false, true]) {
      const last = icon(style.id, at(0.4, true), { bar }).shapes.at(-1);
      assert.equal(last.fill, '#FFE14D', `${style.id}, bar ${bar}`);
      assert.deepEqual(last.tf, [17, style.id === 'health' && !bar ? 47 : 21, 1.7]);
      assert.notEqual(icon(style.id, at(0.4), { bar }).shapes.at(-1).fill, '#FFE14D');
    }
  }
});

test('a browser that hides the battery gets the plain face, whatever the shape', () => {
  const hidden = { level: 1, charging: true, hiddenBy: 'Brave' };
  const plain = icon('sidekick', hidden).shapes;
  for (const style of STYLES) assert.ok(same(icon(style.id, hidden, { bar: true }).shapes, plain), style.id);
  assert.ok(!plain.some((sh) => sh.clip || sh.fill === '#FFE14D'));
});

test('every hero has an icon in every shape', () => {
  for (const hero of HEROES) {
    for (const style of STYLES) {
      for (const bar of [false, true]) {
        const scene = icon(style.id, at(0.55), { hero: hero.id, bar });
        assert.ok(scene.shapes.length > 8, `${hero.id} ${style.id}`);
        assert.ok(toSVG(scene).startsWith('<svg '), `${hero.id} ${style.id}`);
      }
    }
  }
});

test('a picture of one\'s own goes into every icon shape', () => {
  setMyHeroes([pictureHero({ id: 'pic-test0001', name: 'Blob', w: 300, h: 200, pad: 6, color: '#19B5A5', stage: '#7A1F3D', focus: null })]);
  try {
    for (const style of STYLES) {
      for (const bar of [false, true]) {
        const shapes = icon(style.id, at(0.5), { hero: 'pic-test0001', bar }).shapes;
        assert.equal(shapes.filter((sh) => sh.img).length, 1, `${style.id}: the picture, once`);
      }
    }
    // in the ring the whole picture is seen, as on the other icons
    const inRing = icon('halo', at(0.5), { hero: 'pic-test0001' }).shapes.find((sh) => sh.img);
    const whole = iconFrame(heroById('pic-test0001'));
    assert.ok(Math.abs(inRing.tf[2] - (70 / 100) * whole.zoom) < 0.001, 'as wide as the inside of the ring');
    assert.ok(Math.abs(inRing.tf[0] + inRing.tf[2] * whole.x - 50) < 0.01 && Math.abs(inRing.tf[1] + inRing.tf[2] * whole.y - 50) < 0.01, 'its middle in the middle of the ring');
    assert.ok(!icon('peek', at(0.5), { hero: 'pic-test0001', bar: true }).shapes.some((sh) => sh.fill === '#19B5A5' && sh.sw === 4), 'a picture has no paws');
  } finally {
    setMyHeroes([]);
  }
});

test('a portrait puts the face in the middle of its circle', () => {
  const citro = heroById('citro');
  const [tx, ty, zoom] = portrait(citro, { level: 0.5, charging: false, mood: 'ok' }, 30, 40, 20)[0].tf;
  assert.ok(Math.abs(zoom - 0.72) < 0.0001, 'a face is shown 1.8 times as big as a whole hero would be');
  assert.ok(Math.abs(tx + zoom * 50 - 30) < 0.01 && Math.abs(ty + zoom * citro.faceY - (40 + 20 * 0.08)) < 0.01, 'a little under the middle, so the hair has room');
});

// ---------- cutting shapes off at an outline ----------

test('shapes that are cut off keep their outline when they are moved', () => {
  const cut = clipped([fill(circ(10, 10, 5), '#123456')], circ(10, 10, 4));
  assert.deepEqual(cut[0].ctf, [0, 0, 1]);
  const moved = place(place(cut, 5, 6, 2), 1, 1, 0.5);
  assert.deepEqual(moved[0].tf, [3.5, 4, 1]);
  assert.deepEqual(moved[0].ctf, moved[0].tf, 'the outline goes where the shape goes');
  assert.equal(place([fill(circ(1, 1, 1), '#000000')], 1, 1)[0].ctf, undefined, 'a shape that is not cut off gets no outline');
  const edged = sticker(moved);
  assert.equal(edged.length, 2);
  assert.deepEqual([edged[0].clip, edged[0].ctf], [moved[0].clip, moved[0].ctf], 'and its white sticker edge is cut off with it');
});

test('SVG: an outline is named once in each drawing, and never twice on a page', () => {
  const scene = icon('halo', at(0.5));
  const one = toSVG(scene), two = toSVG(scene);
  const names = (svg) => [...svg.matchAll(/<clipPath id="([^"]+)"/g)].map((m) => m[1]);
  assert.equal(names(one).length, 1, 'all the hero\'s shapes share one outline');
  assert.notEqual(names(one)[0], names(two)[0], 'two drawings on one page must not share a name');
  const cutShapes = scene.shapes.filter((sh) => sh.clip).length;
  assert.equal(one.split(`clip-path="url(#${names(one)[0]})"`).length - 1, cutShapes);
  assert.ok(one.indexOf('<defs>') < one.indexOf('<path d='), 'named before it is used');
  assert.ok(!toSVG(icon('sidekick', at(0.5))).includes('clipPath'), 'a drawing with nothing cut off has none');
  // a picture that is not loaded is left out, with its outline
  const gone = toSVG({ w: 10, h: 10, shapes: clipped([{ img: 'nowhere/plain', x: 0, y: 0, w: 10, h: 10 }], circ(5, 5, 4)) });
  assert.ok(!gone.includes('clipPath') && !gone.includes('<g'), gone);
});

test('canvas: an outline cuts only its own shape, at its own place', () => {
  const calls = [];
  let depth = 0;
  const ctx = new Proxy({}, {
    get: (target, name) => (name in target ? target[name] : (...args) => {
      if (name === 'save') depth++;
      if (name === 'restore') depth--;
      calls.push([name, depth, ...args.map((a) => (a && a.d ? a.d : a))]);
    }),
    set: (target, name, value) => ((target[name] = value), true),
  });
  globalThis.Path2D = class {
    constructor(d) {
      this.d = d;
    }
  };
  const outline = circ(5, 5, 4);
  const shapes = [fill('M0,0h1v1Z', '#111111'), ...place(clipped([fill('M0,0h2v2Z', '#222222')], outline), 3, 4, 2), fill('M0,0h3v3Z', '#333333')];
  paint(ctx, { w: 10, h: 10, shapes }, 1.5);
  assert.equal(depth, 0, 'every save has its restore');
  const cuts = calls.filter(([name]) => name === 'clip');
  assert.equal(cuts.length, 1);
  assert.equal(cuts[0][2], outline);
  const i = calls.indexOf(cuts[0]);
  assert.deepEqual(calls.slice(i - 2, i).map((c) => c.slice(0, 1).concat(c.slice(2))), [['translate', 3, 4], ['scale', 2, 2]], 'the outline is put in its place first');
  assert.deepEqual(calls.slice(i + 1, i + 3).map((c) => c.slice(0, 1).concat(c.slice(2))), [['scale', 0.5, 0.5], ['translate', -3, -4]], 'and the drawing goes back to where it was');
  const fills = calls.filter(([name]) => name === 'fill');
  assert.equal(fills.length, 3);
  assert.ok(calls.indexOf(fills[2]) > i && calls[i][1] === 2 && fills[2][1] === 2, 'the next shape is drawn after the cut was taken back');
  const restoredBetween = calls.slice(i, calls.indexOf(fills[2])).some(([name]) => name === 'restore');
  assert.ok(restoredBetween, 'the cut ends with its shape');
});

// ---------- old web engines ----------

// The phone app, and the page inside the Android app, also run in the web engine of Android 11
// (Chromium 83). One word it does not know stops the whole page there, with no hero at all. So
// the files of that page stay clear of the newer words of JavaScript. (The extension's own
// background.js is not one of them: every browser that takes the extension knows them.)
test('the phone page uses no JavaScript that Android 11 does not know', () => {
  const root = new URL('../', import.meta.url);
  const core = readFileSync(new URL('app/sw.js', root), 'utf8').match(/const CORE = \[([^\]]+)\]/)[1];
  const files = [...core.matchAll(/'([^']+\.js)'/g)].map((m) => new URL(m[1], new URL('app/', root)));
  assert.ok(files.length >= 10 && files.some((f) => f.pathname.endsWith('/lib/scenes.js')) && files.some((f) => f.pathname.endsWith('/app/app.js')), 'the list of the page\'s files was read');
  const newer = {
    'Object.hasOwn': /\bObject\.hasOwn\b/,
    '.at()': /\.at\(/,
    '.replaceAll()': /\.replaceAll\(/,
    '.findLast()': /\.findLast(Index)?\(/,
    '.toSorted() and its kin': /\.to(Sorted|Reversed|Spliced)\(/,
    'structuredClone': /\bstructuredClone\(/,
    '??= ||= &&=': /(\?\?|\|\||&&)=/,
    'Promise.any': /\bPromise\.any\(/,
    'crypto.randomUUID': /\brandomUUID\(/,
    'await outside a function': /^await\b/m,
  };
  for (const file of files) {
    // (comments may name these words: this very rule is explained beside the code)
    const code = readFileSync(file, 'utf8').replace(/\/\*[^]*?\*\//g, '').replace(/^\s*\/\/.*$/gm, '').replace(/([^:'"`])\/\/ .*$/gm, '$1');
    for (const [word, pattern] of Object.entries(newer)) {
      assert.ok(!pattern.test(code), `${file.pathname.split('/').slice(-2).join('/')} uses ${word}`);
    }
  }
});
