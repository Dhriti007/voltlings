// Parts shared by every hero pack: moods, faces, capes, feet, hands and the
// little person used by the human-shaped heroes.

import { INK, ell, circ, rrect, fill, inked, stroke, place } from './shapes.js';

export const MOODS = ['charging', 'pumped', 'ok', 'worried', 'drained'];

export function moodOf({ level, charging }) {
  if (charging) return 'charging';
  if (level <= 0.1) return 'drained';
  if (level <= 0.2) return 'worried';
  if (level >= 0.8) return 'pumped';
  return 'ok';
}

// ---------- shared body parts ----------

export const cape = (color) =>
  inked('M31,46 C20,58 13,76 9,92 L24,86 L37,94 L50,87 L63,94 L76,86 L91,92 C87,76 80,58 69,46 Z', color);

export const feet = (color, y = 89, dx = 10, rx = 8, ry = 5) => [
  inked(ell(50 - dx, y, rx, ry), color, 3),
  inked(ell(50 + dx, y, rx, ry), color, 3),
];

export const hands = (color, y, x = 21, r = 5.5) => [inked(circ(x, y, r), color, 3), inked(circ(100 - x, y, r), color, 3)];

export const BOLT = 'M2,-11 L-7,2 L-1,2 L-3,11 L7,-3 L1,-3 Z';
export const DROP = 'M0,-6 C3,-2 4.5,1 4.5,3 A4.5,4.5 0 1 1 -4.5,3 C-4.5,1 -3,-2 0,-6 Z';

function eye(mood, ex, { light = false, k = 1 } = {}) {
  const c = light ? '#FFFFFF' : INK;
  if (mood === 'drained') {
    const r = 3.6 * k;
    return [stroke(`M${ex - r},${-r}L${ex + r},${r}M${ex + r},${-r}L${ex - r},${r}`, c, 2.8 * k)];
  }
  if (mood === 'pumped') {
    return [stroke(`M${ex - 4.8 * k},${2 * k}Q${ex},${-6.8 * k} ${ex + 4.8 * k},${2 * k}`, c, 3 * k)];
  }
  const rx = (mood === 'worried' ? 3.3 : mood === 'charging' ? 4.6 : 4) * k;
  const ry = (mood === 'worried' ? 4.1 : mood === 'charging' ? 5.9 : 5.2) * k;
  if (light) {
    return [fill(ell(ex, 0, rx + 1.8 * k, ry + 1.8 * k), '#FFFFFF'), fill(ell(ex + 0.5 * k, 0.8 * k, rx * 0.62, ry * 0.62), INK)];
  }
  const out = [fill(ell(ex, 0, rx, ry), INK), fill(circ(ex - 1.3 * k, -1.9 * k, 1.5 * k), '#FFFFFF')];
  if (mood === 'charging') out.push(fill(circ(ex + 1.7 * k, 2.4 * k, 0.9 * k), '#FFFFFF'));
  return out;
}

function mouth(mood, light = false) {
  const c = light ? '#FFFFFF' : INK;
  if (mood === 'pumped' || mood === 'charging') return [{ d: 'M-7,9 Q0,20 7,9 Z', fill: '#D6336C', stroke: c, sw: 2.6 }];
  if (mood === 'worried') return [stroke('M-6,13 Q-3,9.5 0,13 T6,13', c, 2.8)];
  if (mood === 'drained') return [{ d: ell(0, 13.5, 3, 3.6), fill: light ? '#FFFFFF' : INK }];
  return [stroke('M-6,10 Q0,16.5 6,10', c, 3)];
}

// A face, centred on (x, y). Options pick the eyewear and small details.
export function face(mood, o = {}) {
  const { x = 50, y = 54, gap = 11, s = 1, wear = null, wearColor = INK, light = false, blush = true, brows = false, strap = 27, mw = 27, lens = 10.4, blushX = 8.5, worryBrows = true } = o;
  const out = [];
  const sides = [-gap, gap];
  const lowMood = mood === 'worried' || mood === 'drained';

  if (wear === 'domino') {
    out.push(inked(`M${-mw},-5 Q0,-12 ${mw},-5 Q${mw + 2},6 ${mw - 10},8 Q8,8 0,3 Q-8,8 ${10 - mw},8 Q${-mw - 2},6 ${-mw},-5 Z`, wearColor, 2.6));
    for (const ex of sides) out.push(inked(ell(ex, 0, 6.2, 6.6), '#FFFFFF', 1.8));
    for (const ex of sides) out.push(...eye(mood, ex, { k: 0.74 }));
  } else if (wear === 'goggles') {
    out.push(fill(rrect(-strap, -4.5, strap * 2, 9, 4), '#3A3556'));
    for (const ex of sides) {
      out.push(fill(circ(ex, 0, lens), INK), fill(circ(ex, 0, lens - 1.8), wearColor), fill(circ(ex, 0, lens - 4.1), '#FFFFFF'));
    }
    for (const ex of sides) out.push(...eye(mood, ex, { k: (0.72 * lens) / 10.4 }));
  } else if (wear === 'shades') {
    out.push(stroke(`M${-gap + 7},-1.5 L${gap - 7},-1.5`, INK, 2.6));
    for (const ex of sides) {
      out.push(inked(rrect(ex - 8.5, -6.5, 17, 12.5, 5.5), '#2A2440', 2.4));
      out.push(stroke(`M${ex - 4.5},-3 L${ex - 1},-3`, '#FFFFFF', 1.8, { op: 0.8 }));
    }
    if (mood === 'drained') out.push(stroke(`M${gap - 3},-6 L${gap + 1},-1.5 L${gap - 2},0.5 L${gap + 2},5.5`, '#FFFFFF', 1.5));
  } else {
    for (const ex of sides) out.push(...eye(mood, ex, { light }));
  }

  if (wear === 'band') {
    out.push(inked('M-30,-12 Q0,-22 30,-12 L29,-5 Q0,-15 -29,-5 Z', wearColor, 2.6));
    out.push(inked('M29,-10 L44,-17 L40,-8 Z', wearColor, 2.4), inked('M29,-8 L42,-1 L35,0 Z', wearColor, 2.4));
    out.push(inked(circ(29.5, -9, 3.4), wearColor, 2.4));
  }

  const browC = light ? '#FFFFFF' : INK;
  const browY = wear === 'shades' || wear === 'goggles' ? -4 : 0;
  if (mood === 'worried' && worryBrows && wear !== 'domino' && wear !== 'band') {
    out.push(stroke(`M${-gap - 5},${-9 + browY} L${-gap + 4},${-12.5 + browY}`, browC, 2.6));
    out.push(stroke(`M${gap + 5},${-9 + browY} L${gap - 4},${-12.5 + browY}`, browC, 2.6));
  } else if (brows && !lowMood) {
    out.push(stroke(`M${-gap - 5},-11.5 L${-gap + 4.5},-8.5`, browC, 3.2));
    out.push(stroke(`M${gap + 5},-11.5 L${gap - 4.5},-8.5`, browC, 3.2));
  }

  if (blush && !light) {
    for (const ex of sides) out.push(fill(ell(ex + Math.sign(ex) * blushX, 7.5, 4, 2.6), '#FF8FA3', { op: 0.6 }));
  }
  out.push(...mouth(mood, light));
  if (mood === 'worried') out.push({ ...inked(DROP, '#7FD8FF', 2), tf: [gap + 15, -14, 1] });
  return place(out, x, y, s);
}

// ---------- human-shaped heroes ----------

export const SKIN = { light: '#FFD9B8', tan: '#EDB98A', brown: '#C68B5F', deep: '#9B6A48' };

// A limb with an ink outline: a thick ink stroke under a thinner colour stroke.
export const limb = (d, color, w = 7) => [stroke(d, INK, w + 4.4), stroke(d, color, w)];

const SLIM_CAPE = 'M37,57 C28,66 23,78 20,91 L31,86 L40,92 L50,87 L60,92 L69,86 L80,91 C77,78 72,66 63,57 Z';

const ARMS = {
  hips: { l: 'M39,63 Q28,65 31.5,75', r: 'M61,63 Q72,65 68.5,75', lh: [31.5, 75.5], rh: [68.5, 75.5] },
  up: { l: 'M39,63 Q28,65 31.5,75', r: 'M61,63 Q73.5,62 74,51', lh: [31.5, 75.5], rh: [74, 50] },
  cheer: { l: 'M39,63 Q26.5,62 26,51', r: 'M61,63 Q73.5,62 74,51', lh: [26, 50], rh: [74, 50] },
};

// A small person with a big head: cape, legs, arms, torso, head, hair, face, hands.
// Each hero passes its colours plus a few extra shapes for hair, emblem and props:
//   back      behind the body          hairBack  behind the head
//   hair      on the head, under the face        chest   on the torso
//   front     in front of everything
// `peek` is set when the hero hides behind the battery, so raised arms come down.
export function person(o) {
  const { mood, skin, suit, sleeve = suit, glove = suit, boot = glove, belt, cape: capeColor } = o;
  const { pose = 'hips', peek = false, ears = true, back = [], hairBack = [], hair = [], chest = [], front = [] } = o;
  const arms = ARMS[peek ? 'hips' : pose] || ARMS.hips;
  return [
    ...(capeColor ? [inked(SLIM_CAPE, capeColor)] : []),
    ...back,
    inked(rrect(38.5, 78, 10, 12, 4), suit, 3),
    inked(rrect(51.5, 78, 10, 12, 4), suit, 3),
    inked(rrect(36.5, 86, 12.5, 7.5, 3.6), boot, 3),
    inked(rrect(51, 86, 12.5, 7.5, 3.6), boot, 3),
    ...limb(arms.l, sleeve),
    ...limb(arms.r, sleeve),
    inked(rrect(36, 57, 28, 26, 9), suit),
    ...(belt ? [stroke('M38.6,76 L61.4,76', belt, 3.4)] : []),
    ...chest,
    ...hairBack,
    ...(ears ? [inked(circ(28, 43, 4), skin, 3), inked(circ(72, 43, 4), skin, 3)] : []),
    inked(circ(50, 40, 22.5), skin),
    ...hair,
    ...face(mood, { y: 43, gap: 9.5, blushX: 5.5, mw: 21, strap: 22, lens: 9.2, ...(o.face || {}) }),
    inked(circ(arms.lh[0], arms.lh[1], 4.7), glove, 2.6),
    inked(circ(arms.rh[0], arms.rh[1], 4.7), glove, 2.6),
    ...front,
  ];
}
