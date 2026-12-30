// Puts a hero and a battery together. Everything here returns a "scene":
//   { w, h, shapes }  (see shapes.js for how scenes are drawn)

import { INK, rrect, ell, arc, fill, inked, stroke, place, sticker, numberShapes, textOn } from './shapes.js';
import { heroById, drawHero, moodOf, BOLT } from './cast.js';

export const LEVEL_COLORS = { good: '#2FBF71', warn: '#FFB703', low: '#E5383B' };

export const PALETTES = [
  { id: 'auto', name: 'Traffic light' },
  { id: 'hero', name: "Hero's colour" },
  { id: 'mint', name: 'Mint', color: '#16C7A8' },
  { id: 'sky', name: 'Sky', color: '#3B9BFF' },
  { id: 'grape', name: 'Grape', color: '#8B5CF6' },
  { id: 'pink', name: 'Pink', color: '#FF5FA2' },
  { id: 'tangerine', name: 'Tangerine', color: '#FF8A1F' },
];

export const STYLES = [
  { id: 'sidekick', name: 'Sidekick' },
  { id: 'peek', name: 'Peekaboo' },
  { id: 'halo', name: 'Halo' },
  { id: 'health', name: 'Health bar' },
];

const clamp = (v) => Math.max(0, Math.min(1, Number(v) || 0));
export const percent = (battery) => Math.round(clamp(battery.level) * 100);

// Low battery always turns red, whatever palette is picked, so the warning is never lost.
export function fillColor(battery, palette, hero) {
  const level = clamp(battery.level);
  if (!battery.charging && level <= 0.2) return LEVEL_COLORS.low;
  if (palette === 'hero') return hero.color;
  const fixed = PALETTES.find((p) => p.id === palette && p.color);
  if (fixed) return fixed.color;
  return battery.charging || level > 0.5 ? LEVEL_COLORS.good : LEVEL_COLORS.warn;
}

// A battery cell: white body, coloured fill, small cap on the right.
function cell(x, y, w, h, level, color) {
  const r = Math.min(16, h / 2.6);
  const inset = 6;
  const shapes = [inked(rrect(x, y, w, h, r), '#FFFFFF', 5)];
  const fw = (w - inset * 2) * clamp(level);
  if (fw > 0.5) {
    const width = Math.max(fw, 7);
    shapes.push(fill(rrect(x + inset, y + inset, width, h - inset * 2, r - inset + 1), color));
    if (width > 16) shapes.push(fill(rrect(x + inset + 4, y + inset + 3.5, width - 8, 4.5, 2.25), '#FFFFFF', { op: 0.4 }));
  }
  shapes.push(fill(rrect(x + w + 1.5, y + h / 2 - 10, 8, 20, 3.5), INK));
  return shapes;
}

const LAYOUTS = {
  // Hero stands beside a wide battery.
  sidekick({ hero, heroShapes, level, color, pct }) {
    return {
      w: 248,
      h: 112,
      shapes: [
        ...place(heroShapes, 4, 6, 1),
        ...cell(112, 32, 118, 50, level, color),
        ...numberShapes(pct + '%', 171, 57, 22, { outlineWidth: 5 }),
      ],
    };
  },

  // Hero peeks over the top of the battery, paws on the edge. (A picture has no paws.)
  peek({ hero, heroShapes, level, color, pct }) {
    const dy = 67 - hero.faceY;
    const paws = hero.paws === false ? [] : [inked(ell(60, 88.5, 6.5, 5), hero.skin, 3), inked(ell(100, 88.5, 6.5, 5), hero.skin, 3)];
    return {
      w: 170,
      h: 156,
      shapes: [
        ...place(heroShapes, 30, dy, 1),
        ...cell(12, 88, 136, 56, level, color),
        ...paws,
        ...numberShapes(pct + '%', 80, 116, 24, { outlineWidth: 5 }),
      ],
    };
  },

  // A ring around the hero that empties clockwise.
  halo({ hero, heroShapes, level, color, pct }) {
    const cx = 75;
    const cy = 72;
    const r = 58;
    const shapes = [stroke(arc(cx, cy, r, 0, 360), INK, 17), stroke(arc(cx, cy, r, 0, 360), '#ECEAF4', 11)];
    if (level > 0.004) shapes.push(stroke(arc(cx, cy, r, 0, Math.max(level * 360, 1)), color, 11));
    shapes.push(...place(heroShapes, cx - 39, cy - 41.5, 0.78));
    shapes.push(fill(rrect(cx - 29, 124, 58, 27, 13.5), INK));
    shapes.push(...numberShapes(pct + '%', cx, 137.5, 13.5, { color: '#FFFFFF' }));
    return { w: 150, h: 158, shapes };
  },

  // A chunky five-block health bar under the hero, like a game.
  health({ hero, heroShapes, level, color, pct }) {
    const shapes = [...place(heroShapes, 30, 2, 1)];
    const blocks = 5;
    const bw = 17;
    const gap = 3;
    for (let i = 0; i < blocks; i++) {
      const x = 8 + i * (bw + gap);
      const part = clamp(level * blocks - i);
      shapes.push(inked(rrect(x, 113, bw, 23, 5), '#FFFFFF', 3.5));
      if (part > 0.04) shapes.push(fill(rrect(x + 3.5, 116.5, Math.max((bw - 7) * part, 2.5), 16, 2.5), color));
    }
    shapes.push(fill(rrect(110, 112, 44, 25, 12.5), INK));
    shapes.push(...numberShapes(pct + '%', 132, 124.5, 11.5, { color: '#FFFFFF' }));
    return { w: 162, h: 146, shapes };
  },
};

// Some browsers do not tell the truth about the battery (see lib/browser.js). The
// reading then carries `hiddenBy`, and the hero is drawn on its own, calm, with no
// battery and no number, rather than with a level that would be wrong.
export const isHidden = (battery) => !!(battery && battery.hiddenBy);
const UNKNOWN = { level: 0.6, charging: false, mood: 'ok' };

function heroAlone(hero, { keyline = true } = {}) {
  const shapes = drawHero(hero, UNKNOWN, { bolt: false });
  return { w: 112, h: 112, shapes: place(keyline ? sticker(shapes) : shapes, 6, 6, 1) };
}

// The main picture: hero + battery in the chosen style.
// `keyline` adds the white sticker edge (wanted everywhere except tiny sizes).
export function buildScene(settings, battery, { keyline = true } = {}) {
  const hero = heroById(settings.hero);
  if (isHidden(battery)) return heroAlone(hero, { keyline });
  const level = clamp(battery.level);
  const state = { level, charging: !!battery.charging, mood: battery.mood || moodOf({ level, charging: battery.charging }) };
  const layout = LAYOUTS[settings.style] || LAYOUTS.sidekick;
  const scene = layout({
    hero,
    heroShapes: drawHero(hero, { ...state, peek: settings.style === 'peek' }),
    level,
    color: fillColor(battery, settings.palette, hero),
    pct: percent(battery),
  });
  if (keyline) scene.shapes = sticker(scene.shapes);
  return scene;
}

// Just the hero, for the picker tiles.
export function heroScene(heroId, state = { level: 0.6, charging: false, mood: 'ok' }, { keyline = true, pad = 5 } = {}) {
  const shapes = drawHero(heroById(heroId), state, { bolt: false });
  return { w: 100, h: 100, shapes: keyline ? sticker(shapes, pad) : shapes };
}

// How a hero is framed in a small square icon: which point of its 100 x 100 box goes
// where, and how far it is zoomed in. `bar` leaves room underneath for a level bar.
// A drawn hero shows its face. A picture shows the part its owner chose (`focus`),
// which is the whole picture unless they say otherwise.
export function iconFrame(hero, bar = false) {
  if (hero.focus) return { zoom: (bar ? 73 : 100) / hero.focus.size, x: hero.focus.x, y: hero.focus.y, at: bar ? 36.5 : 50 };
  return { zoom: bar ? 1.38 : 1.62, x: 50, y: hero.faceY, at: bar ? 38 : 47 };
}

// The hero's shapes as they sit in a small icon of 100 x 100.
export function inIcon(hero, state = UNKNOWN, bar = false) {
  const f = iconFrame(hero, bar);
  return place(drawHero(hero, { ...state, icon: true }, { bolt: false }), 50 - f.zoom * f.x, f.at - f.zoom * f.y, f.zoom);
}

// The toolbar icon: the hero's face, zoomed in. With `bar` it also carries a level bar
// (used when the number badge is switched off).
export function iconScene(settings, battery, { bar = false } = {}) {
  const hero = heroById(settings.hero);
  if (isHidden(battery)) return { w: 100, h: 100, shapes: inIcon(hero, UNKNOWN, false) };
  const level = clamp(battery.level);
  const state = { level, charging: !!battery.charging, mood: moodOf({ level, charging: battery.charging }) };
  const shapes = inIcon(hero, state, bar);
  if (bar) {
    const color = fillColor(battery, settings.palette, hero);
    shapes.push(fill(rrect(1, 74, 98, 25, 10), INK));
    shapes.push(fill(rrect(6, 79, 88, 15, 6), '#FFFFFF'));
    if (level > 0.01) shapes.push(fill(rrect(6, 79, Math.max(88 * level, 9), 15, 6), color));
  }
  if (battery.charging) shapes.push({ ...inked(BOLT, '#FFE14D', 2.2), tf: [17, 21, 1.7] });
  return { w: 100, h: 100, shapes };
}

// ---------- words ----------

export function duration(seconds) {
  const mins = Math.max(1, Math.round(seconds / 60));
  if (mins < 60) return `${mins} min`;
  const h = Math.floor(mins / 60);
  const m = mins % 60;
  return m ? `${h} h ${m} min` : `${h} h`;
}

const usable = (t) => typeof t === 'number' && isFinite(t) && t > 0;

export function describe(battery, hero) {
  if (isHidden(battery)) {
    return {
      pct: null,
      mood: 'ok',
      hidden: true,
      headline: `${hero.name} can't see the battery.`,
      detail: `${battery.hiddenBy} hides the battery level, so Voltlings can't show it here.`,
      title: `${hero.name}: ${battery.hiddenBy} hides the battery level`,
      badge: { text: '?', color: INK, textColor: '#FFFFFF' },
    };
  }
  const pct = percent(battery);
  const mood = moodOf({ level: clamp(battery.level), charging: battery.charging });
  const full = battery.charging && pct >= 100;
  const headline = {
    charging: full ? `${hero.name} is fully charged.` : `${hero.name} is powering up.`,
    pumped: `${hero.name} is fired up.`,
    ok: `${hero.name} is cruising.`,
    worried: `${hero.name} is getting nervous.`,
    drained: `${hero.name} is nearly out.`,
  }[mood];

  let detail;
  if (full) detail = 'Plugged in.';
  else if (battery.charging) detail = usable(battery.chargingTime) ? `Full in about ${duration(battery.chargingTime)}.` : 'Plugged in and charging.';
  else if (usable(battery.dischargingTime)) detail = `About ${duration(battery.dischargingTime)} left.` + (pct <= 20 ? ' Plug in soon.' : '');
  else detail = pct <= 20 ? 'Plug in soon.' : 'Running on battery.';

  return {
    pct,
    mood,
    headline,
    detail,
    title: `${hero.name}: ${pct}%${battery.charging ? ', charging' : ''}`,
    badge: {
      text: String(pct),
      color: fillColor(battery, 'auto', hero),
      textColor: textOn(fillColor(battery, 'auto', hero)),
    },
  };
}
