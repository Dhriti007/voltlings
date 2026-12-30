// The Voltlings cast: every hero from every pack.
//
// A hero is drawn in a 100 x 100 box as a list of shapes (see shapes.js).
// `draw(state)` gets { mood, level, charging, peek } so a hero can react to the
// battery: faces change with the mood, and some heroes glow, erupt or steam.
//
// To add your own hero, copy one entry in a pack file, give it a new id, name and
// colours, and change the paths. To add a whole pack, make a new pack file, list
// it in PACKS and spread its heroes into HEROES. Nothing else needs to change.

import { inked } from './shapes.js';
import { MOODS, moodOf, BOLT } from './parts.js';
import { SOURCES } from './pack-sources.js';
import { EVERYDAY } from './pack-everyday.js';

export { MOODS, moodOf, BOLT };

export const PACKS = [
  { id: 'sources', name: 'Power sources' },
  { id: 'everyday', name: 'Everyday heroes' },
];

export const HEROES = [...SOURCES, ...EVERYDAY];

// Pictures that people add themselves (see pictures.js) are heroes too. They are
// not in HEROES: they are kept on the person's own device, differ from one device
// to the next, and come and go while a page is open. Whoever loads them puts the
// list here, and everything that asks for a hero by its id finds them.
export const MY_PACK = { id: 'mine', name: 'My pictures' };

let mine = [];

export const myHeroes = () => mine;

export function setMyHeroes(list) {
  mine = list;
}

const find = (id) => HEROES.find((h) => h.id === id) || mine.find((h) => h.id === id);

export const knowsHero = (id) => !!find(id);

// A picture that is not on this device (it was added on another one) gives way to the first hero.
export const heroById = (id) => find(id) || HEROES[0];

// A hero in its 100 x 100 box, with a small bolt beside it while charging.
export function drawHero(hero, state, { bolt = true } = {}) {
  const mood = state.mood || moodOf(state);
  const shapes = hero.draw({ level: 1, charging: false, peek: false, ...state, mood });
  if (bolt && mood === 'charging') shapes.push({ ...inked(BOLT, '#FFE14D', 2.6), tf: [13, 18, 1.05] });
  return shapes;
}
