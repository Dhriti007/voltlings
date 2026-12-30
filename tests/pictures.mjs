// Checks of the code that turns somebody's own picture into a hero.
//
//   node tests/pictures.mjs
//
// Needs nothing but Node. The pictures are made here, as plain lists of pixels:
// extension/lib/pictures.js works on those, so no browser is needed to try it.
// (Reading files and saving, in lib/picture-store.js, does need a browser.)

import test from 'node:test';
import assert from 'node:assert/strict';
import * as P from '../extension/lib/pictures.js';
import { sticker, toSVG, setImage, hasImages } from '../extension/lib/shapes.js';
import { HEROES, PACKS, MY_PACK, heroById, knowsHero, setMyHeroes, myHeroes, drawHero } from '../extension/lib/cast.js';
import { buildScene, iconScene, iconFrame, heroScene } from '../extension/lib/scenes.js';

// ---------- pictures to try ----------

const INK = [31, 27, 46], TEAL = [23, 181, 166], WHITE = [255, 255, 255];

function blank(width, height, colour = WHITE, alpha = 255) {
  const data = new Uint8ClampedArray(width * height * 4);
  for (let i = 0; i < data.length; i += 4) data.set([...colour, alpha], i);
  return { data, width, height };
}

// A soft-edged disc, the way a drawing program would paint it.
function disc(onto, cx, cy, r, colour) {
  for (let y = 0; y < onto.height; y++) {
    for (let x = 0; x < onto.width; x++) {
      const cover = Math.max(0, Math.min(1, r - Math.hypot(x + 0.5 - cx, y + 0.5 - cy) + 0.5));
      if (!cover) continue;
      const i = (y * onto.width + x) * 4;
      const under = (onto.data[i + 3] / 255) * (1 - cover), all = cover + under;
      for (let c = 0; c < 3; c++) onto.data[i + c] = (colour[c] * cover + onto.data[i + c] * under) / all;
      onto.data[i + 3] = Math.round(all * 255);
    }
  }
  return onto;
}

// A teal ball with an ink outline and one white eye, on white paper, off centre.
function drawing() {
  const paper = blank(300, 240);
  disc(paper, 170, 130, 80, INK);
  disc(paper, 170, 130, 70, TEAL);
  disc(paper, 150, 110, 16, WHITE);
  return paper;
}

// Fills its whole rectangle, with no one colour around its edge.
function photo(width = 320, height = 200) {
  const out = blank(width, height);
  for (let y = 0; y < height; y++) {
    for (let x = 0; x < width; x++) out.data.set([40 + (x * 200) / width, 80 + (y * 150) / height, 200 - (x * 120) / width, 255], (y * width + x) * 4);
  }
  return out;
}

const pixel = (b, x, y) => [...b.data.subarray((y * b.width + x) * 4, (y * b.width + x) * 4 + 4)];

// ---------- cutting out ----------

test('a plain background is found, and a photo has none', () => {
  assert.deepEqual(P.plainBackground(drawing()), WHITE);
  assert.equal(P.plainBackground(photo()), null);
  assert.equal(P.seeThrough(drawing()), false);
  assert.equal(P.seeThrough(disc(blank(100, 100, WHITE, 0), 50, 50, 30, TEAL)), true);
});

test('a drawing on white paper is cut out along its outline', () => {
  const made = P.makePicture(drawing());
  assert.equal(made.cut, true);
  assert.equal(made.canCut, true);
  // the ball is 160 across; cut to it, with the soft rim
  assert.ok(Math.abs(made.plain.width - 161) <= 2 && Math.abs(made.plain.height - 161) <= 2, `${made.plain.width} x ${made.plain.height}`);
  assert.equal(pixel(made.plain, 0, 0)[3], 0, 'the corner is see-through');
  const middle = pixel(made.plain, 80, 120);
  assert.deepEqual(middle, [...TEAL, 255], 'the middle is untouched');
  const eye = pixel(made.plain, 60, 60);
  assert.deepEqual(eye, [...WHITE, 255], 'white inside the subject stays');
});

test('the rim has the colour of the subject, so no pale line is left', () => {
  const { plain } = P.makePicture(drawing());
  let rim = 0;
  for (let i = 0; i < plain.data.length; i += 4) {
    const a = plain.data[i + 3];
    if (a === 0 || a === 255) continue;
    rim++;
    assert.ok(Math.max(plain.data[i], plain.data[i + 1], plain.data[i + 2]) < 90, `a rim pixel is pale: ${plain.data.subarray(i, i + 4)}`);
  }
  assert.ok(rim > 100, 'the rim is soft, not jagged');
});

test('a photo keeps its background and gets round corners', () => {
  const made = P.makePicture(photo());
  assert.equal(made.cut, false);
  assert.equal(made.canCut, false);
  assert.equal(made.plain.width, 320);
  assert.equal(pixel(made.plain, 0, 0)[3], 0);
  assert.equal(pixel(made.plain, 160, 100)[3], 255);
});

test('the background can be left where it is', () => {
  const made = P.makePicture(drawing(), { cut: false });
  assert.equal(made.cut, false);
  assert.equal(made.canCut, true);
  assert.equal(made.plain.width, 300);
});

test('a picture that is nearly all background is not cut to nothing', () => {
  const faint = disc(blank(200, 200), 100, 100, 40, [246, 246, 246]);
  const made = P.makePicture(faint);
  assert.equal(made.cut, false);
  assert.equal(made.plain.width, 200);
  const flat = P.makePicture(blank(64, 64, [59, 155, 255]));
  assert.equal(flat.plain.width, 64);
});

test('a picture with see-through parts is taken as it is', () => {
  const sticker = disc(blank(200, 160, WHITE, 0), 120, 80, 50, TEAL);
  const made = P.makePicture(sticker);
  assert.equal(made.cut, false);
  assert.equal(made.canCut, false);
  assert.ok(Math.abs(made.plain.width - 101) <= 2, String(made.plain.width));
  assert.equal(pixel(made.plain, 50, 50)[3], 255);
});

// ---------- size, edge, colours ----------

test('a big picture is made smaller, and its colours stay', () => {
  const made = P.makePicture(photo(1600, 1000));
  assert.equal(made.plain.width, P.SIDE);
  assert.equal(made.plain.height, 320);
  const [r, g, b, a] = pixel(made.plain, 256, 160);
  assert.equal(a, 255);
  assert.ok(Math.abs(r - 140) < 4 && Math.abs(g - 155) < 4 && Math.abs(b - 140) < 4, `${r} ${g} ${b}`);
});

test('shrinking does not let see-through pixels darken the rim', () => {
  const half = blank(40, 40, [255, 0, 0], 0);
  for (let y = 0; y < 40; y++) for (let x = 20; x < 40; x++) half.data.set([0, 200, 0, 255], (y * 40 + x) * 4);
  const small = P.shrink(half, 4, 4);
  assert.deepEqual(pixel(small, 1, 1), [0, 0, 0, 0].map((v, i) => (i === 3 ? 0 : v)));
  assert.deepEqual(pixel(small, 2, 1), [0, 200, 0, 255]);
  const mixed = P.shrink(half, 1, 1);
  assert.deepEqual(pixel(mixed, 0, 0).slice(0, 3), [0, 200, 0], 'the red of the see-through half is not mixed in');
});

test('the white edge follows the shape, five units wide', () => {
  const made = P.makePicture(drawing());
  const reach = (P.EDGE * made.plain.width) / P.BOX.size;
  assert.equal(made.pad, Math.ceil(reach) + 2);
  assert.equal(made.edge.width, made.plain.width + 2 * made.pad);
  const mid = made.edge.height >> 1;
  assert.deepEqual(pixel(made.edge, made.edge.width >> 1, mid), [255, 255, 255, 255], 'white under the picture');
  assert.equal(pixel(made.edge, 0, 0)[3], 0, 'nothing in the corner');
  // along the middle row the edge starts about `reach` pixels before the ball does
  let first = 0;
  while (pixel(made.edge, first, mid)[3] < 128) first++;
  assert.ok(Math.abs(made.pad - first - reach) <= 1.5, `${made.pad - first} for ${reach}`);
});

test('the picture without its colours', () => {
  const made = P.makePicture(drawing());
  const [r, g, b, a] = pixel(made.grey, 80, 120);
  assert.ok(r === g && g === b && a === 255, `${r} ${g} ${b} ${a}`);
  assert.equal(made.grey.width, made.plain.width);
});

test('colours for the battery and the stage come from the picture', () => {
  const teal = P.makePicture(drawing());
  assert.match(teal.color, /^#[0-9A-F]{6}$/);
  const [r, g, b] = [1, 3, 5].map((i) => parseInt(teal.color.slice(i, i + 2), 16));
  assert.ok(g > r + 80 && b > r + 60, `a teal picture gives ${teal.color}`);
  assert.ok(['#C2255C', '#7B1E3A', '#A63A1E'].includes(teal.stage), `its stage is a red from the drawn heroes: ${teal.stage}`);
  const grey = P.makePicture(disc(blank(100, 100), 50, 50, 30, [90, 90, 90]));
  assert.deepEqual([grey.color, grey.stage], ['#8B5CF6', '#3B2F7F'], 'a picture without colours gets the app\'s own');
});

test('the small picture for the picker is square', () => {
  const made = P.makePicture(drawing());
  assert.deepEqual([made.thumb.width, made.thumb.height], [P.THUMB, P.THUMB]);
  assert.equal(pixel(made.thumb, 64, 64)[3], 255);
  assert.equal(pixel(made.thumb, 0, 0)[3], 0);
});

// ---------- names ----------

test('names', () => {
  assert.equal(P.nameFrom('my_dog-2.final.PNG'), 'My dog 2 final');
  assert.equal(P.nameFrom('Photo of Bruno.jpg'), 'Photo of Bruno');
  assert.equal(P.nameFrom('Robot2000.webp'), 'Robot2000');
  assert.equal(P.nameFrom('\u732b.png'), '\u732b');
  // a name that a camera, a phone or a chat made up is not used
  for (const file of ['', 'IMG_20261230_101500.jpg', 'IMG-20261230-WA0012.jpg', 'PXL_20261230_101500123.jpg', 'DSC01234.JPG', '1000000018.png', 'WhatsApp Image 2026-12-30 at 10.15.00.jpeg', 'Screenshot_20261230-101500.png', 'cfa9fd2d-image.png', '7.png']) assert.equal(P.nameFrom(file), 'My picture', file);
  assert.equal(P.nameFrom('<b>|x|</b>.png'), 'B x /b');
  assert.equal(P.tidyName('  a|b\n<c>  '), 'A b c');
  assert.equal(P.tidyName('x'.repeat(40)).length, 18);
  assert.equal(P.tidyName(' '), '');
  assert.equal(P.freshName('Cat', ['Dog']), 'Cat');
  assert.equal(P.freshName('Cat', ['Cat', 'Cat 2']), 'Cat 3');
  assert.equal(P.freshName('x'.repeat(18), ['x'.repeat(18)]), 'x'.repeat(16) + ' 2');
  assert.ok(P.isPictureId('pic-ab12cd34') && !P.isPictureId('citro') && !P.isPictureId('pic-../../x') && !P.isPictureId('pic-ABCDEFGH'));
});

// ---------- the hero ----------

const record = { id: 'pic-test0001', name: 'Ball', w: 161, h: 161, pad: 12, color: '#33DEEB', stage: '#7B1E3A', focus: null };

test('a picture is a hero like the others', () => {
  const hero = P.pictureHero(record);
  assert.equal(hero.pack, MY_PACK.id);
  assert.equal(hero.paws, false);
  assert.deepEqual(hero.focus, P.WHOLE);
  const [picture] = hero.draw({ mood: 'ok' });
  assert.equal(picture.img, 'pic-test0001/plain');
  assert.deepEqual([picture.x, picture.y, picture.w, picture.h], [8, 9, 84, 84], 'it fills its place in the box');
  assert.equal(picture.key.img, 'pic-test0001/edge');
  assert.ok(picture.key.x < picture.x && picture.key.w > picture.w, 'its white edge is wider');
});

test('a wide and a tall picture are fitted, not stretched', () => {
  assert.deepEqual(P.boxOf(400, 200), { x: 8, y: 30, w: 84, h: 42 });
  assert.deepEqual(P.boxOf(100, 400), { x: 39.5, y: 9, w: 21, h: 84 });
});

test('the mood shows in signs, because a picture cannot change its face', () => {
  const hero = P.pictureHero(record);
  const shapes = (mood) => hero.draw({ mood });
  assert.equal(shapes('ok').length, 1);
  assert.equal(shapes('charging').length, 1, 'the bolt is added for every hero alike, by drawHero');
  assert.equal(drawHero(hero, { level: 0.5, charging: true }).length, 2);
  assert.equal(shapes('pumped').length, 3, 'two sparkles');
  assert.equal(shapes('worried').length, 2, 'a drop of sweat');
  assert.equal(shapes('drained')[0].img, 'pic-test0001/grey');
  assert.equal(shapes('drained').length, 1);
});

test('in a small icon the signs stay inside the close-up', () => {
  const hero = P.pictureHero({ ...record, focus: { x: 50, y: 30, size: 30 } });
  const drop = hero.draw({ mood: 'worried', icon: true })[1];
  assert.ok(drop.tf[0] > 35 && drop.tf[0] < 65 && drop.tf[1] > 15 && drop.tf[1] < 45, String(drop.tf));
  const wide = hero.draw({ mood: 'worried' })[1];
  assert.ok(wide.tf[0] > 80, 'in the whole view it sits at the corner of the picture');
});

test('a close-up is kept sensible', () => {
  assert.deepEqual(P.tidyFocus(null), P.WHOLE);
  assert.deepEqual(P.tidyFocus({ x: 500, y: -3, size: 1 }), { x: 100, y: 0, size: 18 });
  assert.deepEqual(P.tidyFocus({ x: 40, y: 35, size: 500 }), { x: 40, y: 35, size: P.WHOLE.size });
});

// ---------- in the drawings ----------

test('pictures are heroes of their own pack, beside the drawn ones', () => {
  setMyHeroes([P.pictureHero(record)]);
  assert.equal(myHeroes().length, 1);
  assert.ok(knowsHero('pic-test0001') && knowsHero('citro') && !knowsHero('pic-other000'));
  assert.equal(heroById('pic-test0001').name, 'Ball');
  assert.equal(heroById('pic-other000').id, 'citro', 'a picture that is not on this device gives way to the first hero');
  assert.ok(!PACKS.some((p) => p.id === MY_PACK.id) && !HEROES.some((h) => h.pack === MY_PACK.id), 'the lists of drawn heroes are as they were');
});

test('a sticker gets the picture\'s own white edge', () => {
  const hero = heroById('pic-test0001');
  const shapes = sticker(drawHero(hero, { level: 0.9, charging: false }));
  assert.equal(shapes[0].img, 'pic-test0001/edge', 'the edges come first, under everything');
  assert.equal(shapes.filter((sh) => sh.img).length, 2);
  assert.equal(shapes.length, 6, 'two sparkles and their white edges');
});

test('SVG shows a picture when it is loaded, and leaves it out when it is not', () => {
  const scene = heroScene('pic-test0001');
  assert.equal(hasImages(scene), true);
  assert.ok(!toSVG(scene).includes('<image'));
  setImage('pic-test0001/plain', { url: 'blob:x?a=1&b="2"' });
  setImage('pic-test0001/edge', { url: 'blob:y' });
  const svg = toSVG(scene);
  assert.equal(svg.match(/<image /g).length, 2);
  assert.ok(svg.includes('href="blob:x?a=1&amp;b=&quot;2&quot;" x="8" y="9" width="84" height="84"'), svg);
  assert.ok(svg.indexOf('blob:y') < svg.indexOf('blob:x'), 'the edge lies under the picture');
  setImage('pic-test0001/plain', null);
  setImage('pic-test0001/edge', null);
});

test('every battery shape takes a picture', () => {
  for (const style of ['sidekick', 'peek', 'halo', 'health']) {
    const scene = buildScene({ hero: 'pic-test0001', style, palette: 'hero' }, { level: 0.5, charging: false });
    assert.equal(scene.shapes.filter((sh) => sh.img).length, 2, style);
  }
  const paws = (hero) => buildScene({ hero, style: 'peek', palette: 'auto' }, { level: 0.5, charging: false }, { keyline: false }).shapes.length - drawHero(heroById(hero), { level: 0.5, charging: false, peek: true }).length;
  assert.equal(paws('citro') - paws('pic-test0001'), 2, 'a picture has no paws on the battery\'s edge');
});

test('a small icon shows the whole picture, or the close-up its owner chose', () => {
  const whole = iconScene({ hero: 'pic-test0001', palette: 'auto' }, { level: 0.5, charging: false }).shapes[0];
  const zoom = 100 / P.WHOLE.size;
  assert.ok(Math.abs(whole.tf[2] - zoom) < 0.001);
  // the middle of the picture comes to the middle of the icon
  assert.ok(Math.abs(whole.tf[0] + zoom * 50 - 50) < 0.01 && Math.abs(whole.tf[1] + zoom * 51 - 50) < 0.01, String(whole.tf));
  assert.deepEqual(iconFrame(heroById('pic-test0001'), true), { zoom: 73 / P.WHOLE.size, x: 50, y: 51, at: 36.5 }, 'with a level bar underneath it is smaller');

  setMyHeroes([P.pictureHero({ ...record, focus: { x: 40, y: 30, size: 25 } })]);
  assert.deepEqual(iconFrame(heroById('pic-test0001')), { zoom: 4, x: 40, y: 30, at: 50 });
  assert.deepEqual(iconFrame(heroById('citro')), { zoom: 1.62, x: 50, y: 56, at: 47 }, 'a drawn hero shows its face, as before');
  setMyHeroes([]);
});

test('the drawn heroes have no pictures in them', () => {
  for (const hero of HEROES) assert.equal(hasImages(heroScene(hero.id)), false, hero.id);
});
