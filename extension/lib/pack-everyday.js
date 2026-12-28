// Pack 2, "Everyday heroes": twelve caped people, each powered by an everyday
// kind of energy. All original to Voltlings.
//
// They share one small body (see `person` in parts.js). A hero only sets colours
// and adds its own hair, emblem and props.

import { INK, ell, circ, rrect, star, fill, inked, stroke, mix } from './shapes.js';
import { person, limb, SKIN } from './parts.js';

const awake = ({ level, charging }) => charging || level > 0.2;
const glow = ({ level, charging }) => (charging ? 1 : level);
const rays = (list, color = '#FFE873') => list.flatMap((d) => [stroke(d, INK, 5.2), stroke(d, color, 2.4)]);
const hexagon = (cx, cy, r) => star(cx, cy, r, r * Math.cos(Math.PI / 6), 6);

const HAIR_SHORT = 'M27.5,41 C24,22 38,13 51,14 C65,14 77,24 72.5,41 C69,33 63,28 55,29.5 C47,31 41,27 36,30 C31,33 29,37 27.5,41 Z';
const HELMET = 'M26.5,38.5 C24,20 38,12 50,12 C62,12 76,20 73.5,38.5 C66,35 58,33.5 50,33.5 C42,33.5 34,35 26.5,38.5 Z';

export const EVERYDAY = [
  {
    id: 'relay',
    pack: 'everyday',
    name: 'Relay',
    power: 'Strong signal',
    stage: '#7B1E3A',
    color: '#20C997',
    skin: '#243B8A',
    faceY: 43,
    draw: (s) =>
      person({
        ...s,
        skin: SKIN.tan,
        suit: '#20C997',
        glove: '#243B8A',
        belt: '#243B8A',
        cape: '#243B8A',
        hair: [
          inked(HAIR_SHORT, '#2B2233'),
          stroke('M73,40 L78,22', INK, 3),
          inked(circ(78.5, 20.5, 3.4), awake(s) ? '#FF6B6B' : '#ADB5BD', 2.2),
          inked(circ(72.5, 43, 5), '#20C997', 2.6),
        ],
        chest: [
          stroke('M44,66.5 Q50,61 56,66.5', '#FFFFFF', 2.2),
          stroke('M46.6,69.4 Q50,66.2 53.4,69.4', '#FFFFFF', 2.2),
          fill(circ(50, 72.2, 1.5), '#FFFFFF'),
        ],
        face: { wear: 'domino', wearColor: '#243B8A' },
      }),
  },
  {
    id: 'plugsy',
    pack: 'everyday',
    name: 'Plugsy',
    power: 'Fast charge',
    stage: '#1D3557',
    color: '#FF922B',
    skin: '#FFF3D6',
    faceY: 43,
    draw: (s) =>
      person({
        ...s,
        skin: SKIN.deep,
        suit: '#FF922B',
        glove: '#FFF3D6',
        belt: '#FFF3D6',
        back: [
          ...limb('M60,61 C73,59 81,67 79,77 C78,84 86,87 88,80', '#495057', 3),
          stroke('M85.5,70.5 L85.5,65.5', INK, 2.4),
          stroke('M90.5,70.5 L90.5,65.5', INK, 2.4),
          inked(rrect(82.5, 70, 11, 10.5, 3.2), '#FFF3D6', 2.6),
        ],
        hair: [
          inked(
            'M28,40 C22,34 25,26 30,25 C29,18 37,14 42,17 C45,11 55,11 58,17 C63,14 71,18 70,25 C75,26 78,34 72,40 C70,34 66,31 62,31 C58,27 52,29 50,31 C46,28 40,28 37,31 C33,31 30,35 28,40 Z',
            '#2B2233'
          ),
        ],
        chest: [inked(circ(50, 67.5, 5.4), '#FFF3D6', 2), stroke('M48,65.6 L48,69', INK, 1.8), stroke('M52,65.6 L52,69', INK, 1.8)],
        face: { brows: true },
      }),
  },
  {
    id: 'pedal',
    pack: 'everyday',
    name: 'Pedal',
    power: 'Pedal power',
    stage: '#0F766E',
    color: '#D6336C',
    skin: '#343A40',
    faceY: 43,
    draw: (s) =>
      person({
        ...s,
        pose: 'up',
        skin: SKIN.light,
        suit: '#D6336C',
        glove: '#343A40',
        boot: '#F8F9FA',
        hairBack: [inked('M69,34 C83,31 89,43 83,56 C81,49 77,46 71,46 Z', '#C4572A', 3)],
        hair: [
          inked('M28,41 C27,34 30,30 35,29 L65,29 C70,30 73,34 72,41 C68,36 60,34.5 50,34.5 C40,34.5 32,36 28,41 Z', '#C4572A', 3),
          inked(HELMET, '#FFD43B'),
          stroke('M41,18.5 L39.5,28', INK, 2.6),
          stroke('M50,16.5 L50,27', INK, 2.6),
          stroke('M59,18.5 L60.5,28', INK, 2.6),
        ],
        chest: [
          stroke('M38.6,66 L61.4,66', '#FFD43B', 4.4),
          inked(star(50, 66, 5.6, 4, 8), '#FFFFFF', 1.6),
          fill(circ(50, 66, 1.6), INK),
        ],
        face: { wear: 'goggles', wearColor: '#5CE1E6', worryBrows: false },
      }),
  },
  {
    id: 'soli',
    pack: 'everyday',
    name: 'Soli',
    power: 'Solar cape',
    stage: '#A63A1E',
    color: '#FFD43B',
    skin: '#FFFFFF',
    faceY: 43,
    draw: (s) =>
      person({
        ...s,
        skin: SKIN.brown,
        suit: '#FFD43B',
        glove: '#FFFFFF',
        belt: '#FF922B',
        cape: '#1F4E9E',
        back: [
          stroke('M30.5,68 L25,88.5', '#8FBDF5', 1.5),
          stroke('M69.5,68 L75,88.5', '#8FBDF5', 1.5),
          stroke('M26,76 L35,78.5', '#8FBDF5', 1.5),
          stroke('M74,76 L65,78.5', '#8FBDF5', 1.5),
        ],
        hairBack: [...limb('M30,44 C25,54 26,64 29,72', '#2B2233', 5.5), inked(circ(29.3, 73.5, 3), '#FF922B', 2.2)],
        hair: [
          inked('M27.5,42 C25,22 38,14 50,14 C62,14 75,22 72.5,42 C70,32 62,25 50,25 C38,25 30,32 27.5,42 Z', '#2B2233'),
          inked(star(67.5, 23, 6.4, 3.4, 8), '#FFC531', 2.2),
        ],
        chest: [
          { d: 'M44.5,70.5 A5.5,5.5 0 0 1 55.5,70.5 Z', fill: '#FF922B' },
          stroke('M50,62.2 L50,63.4', '#FF922B', 1.9),
          stroke('M44.4,64.4 L45.3,65.3', '#FF922B', 1.9),
          stroke('M55.6,64.4 L54.7,65.3', '#FF922B', 1.9),
        ],
        face: { wear: 'domino', wearColor: '#FF922B' },
      }),
  },
  {
    id: 'tizzy',
    pack: 'everyday',
    name: 'Tizzy',
    power: 'Static cling',
    stage: '#2251CC',
    color: '#B197FC',
    skin: '#FFD43B',
    faceY: 43,
    draw: (s) => {
      const r = 6.5 + 4 * glow(s);
      const sparks = awake(s)
        ? [inked(star(27, 6.5, 4.6, 1.6, 4), '#FFE14D', 1.6), inked(star(66, 4.8, 3.8, 1.4, 4), '#FFE14D', 1.6), inked(star(10.5, 43, 3.8, 1.4, 4), '#FFE14D', 1.6)]
        : [];
      return person({
        ...s,
        skin: SKIN.tan,
        suit: '#B197FC',
        glove: '#FFD43B',
        belt: '#FFD43B',
        back: [
          stroke(`M69,74 Q80,62 84,${42 + r}`, INK, 1.6),
          { d: `M84,${30 + r} l-2.6,4 h5.2 Z`, fill: '#FF6FB5', stroke: INK, sw: 1.8 },
          inked(ell(84, 30, r * 0.86, r), '#FF6FB5', 2.6),
          stroke(`M${84 - r * 0.45},${30 - r * 0.45} q${r * 0.12},${-r * 0.3} ${r * 0.42},${-r * 0.36}`, '#FFFFFF', 1.8, { op: 0.85 }),
        ],
        hairBack: [inked(star(50, 33, 31, 24.5, 15, -90), '#7048C9')],
        hair: [inked('M29.5,36 L33.5,28.5 L38,34 L43,26 L48,33 L53,25.5 L58,33 L63,27 L67,34 L70.5,36 C68,21 32,21 29.5,36 Z', '#7048C9', 3), ...sparks],
        chest: [inked(star(50, 67.5, 5.6, 2, 4), '#FFE14D', 1.5)],
      });
    },
  },
  {
    id: 'snooze',
    pack: 'everyday',
    name: 'Snooze',
    power: 'Power nap',
    stage: '#3B2F7F',
    color: '#74C0FC',
    skin: SKIN.deep,
    faceY: 43,
    draw: (s) =>
      person({
        ...s,
        skin: SKIN.deep,
        suit: '#A5D8FF',
        glove: SKIN.deep,
        boot: '#FFA8C5',
        cape: '#5C7CFA',
        back: [fill(star(27.5, 79, 3.4, 1.5, 5), '#FFE14D'), fill(star(72.5, 77, 3.4, 1.5, 5), '#FFE14D')],
        hair: [
          inked(
            'M27.5,40 C24,25 34,14 45,15 C44,10 49,8 51,12.5 C55,9 60,11 59.5,15.5 C70,17 77,27 72.5,40 C69,32 63,28 56,30 C49,32 41,28 35,31 C30,33 28,37 27.5,40 Z',
            '#2B2233'
          ),
          inked('M29,29.5 Q50,21 71,29.5 L72.5,35.5 Q50,27.5 27.5,35.5 Z', '#748FFC', 2.6),
          stroke('M38.5,29.6 q3.6,2.6 7.2,0.4', INK, 1.7),
          stroke('M54.3,30 q3.6,2.2 7.2,-0.4', INK, 1.7),
        ],
        chest: [
          fill(circ(50, 65, 1.7), '#FFFFFF'),
          fill(circ(50, 71, 1.7), '#FFFFFF'),
          fill(circ(42.5, 68, 1.2), '#4DABF7'),
          fill(circ(57.5, 68, 1.2), '#4DABF7'),
          fill(circ(44, 78.5, 1.2), '#4DABF7'),
          fill(circ(56, 78.5, 1.2), '#4DABF7'),
        ],
      }),
  },
  {
    id: 'scoville',
    pack: 'everyday',
    name: 'Scoville',
    power: 'Chili heat',
    stage: '#5C7C0A',
    color: '#F03E3E',
    skin: '#C92A2A',
    faceY: 43,
    draw: (s) =>
      person({
        ...s,
        skin: SKIN.brown,
        suit: '#F03E3E',
        glove: '#C92A2A',
        belt: '#C92A2A',
        cape: '#FF922B',
        hair: [
          inked(HAIR_SHORT, '#2B2233'),
          stroke('M50,17 C50,10 54,6.5 60,7.5', INK, 7),
          stroke('M50,17 C50,10 54,6.5 60,7.5', '#2B8A3E', 3.4),
          inked('M30,29 C34,14 66,14 70,29 L64.5,24.5 L60,31 L55,24.5 L50,31 L45,24.5 L40,31 L35.5,24.5 Z', '#40C057', 3),
        ],
        chest: [inked('M44.5,64.5 C49,62.5 55.5,65 56.5,71.5 C52,72 47,70 44.5,64.5 Z', '#FFE066', 1.6), stroke('M44.5,64.5 L43,62.6', '#2B8A3E', 2)],
        face: { brows: true },
      }),
  },
  {
    id: 'sproing',
    pack: 'everyday',
    name: 'Sproing',
    power: 'Spring power',
    stage: '#9C36B5',
    color: '#94D82D',
    skin: '#F783AC',
    faceY: 43,
    draw: (s) =>
      person({
        ...s,
        pose: 'cheer',
        skin: SKIN.tan,
        suit: '#94D82D',
        glove: '#F783AC',
        boot: '#15AABF',
        belt: '#F783AC',
        hairBack: [inked('M28,38 L20.5,42 L26,45 L21.5,50 L30,50 Z', '#FF922B', 2.6), inked('M72,38 L79.5,42 L74,45 L78.5,50 L70,50 Z', '#FF922B', 2.6)],
        hair: [inked(HELMET, '#15AABF'), stroke('M50,13.6 L50,32', '#FFE14D', 5)],
        chest: [stroke('M50,68.4 C50,66.4 53,66.4 53,69 C53,72 47,72 47,68 C47,63.4 55.6,63.4 55.6,69', '#FFFFFF', 1.9)],
        front: [
          stroke('M38.5,94 L47,95.3 L38.5,96.6 L47,97.9', INK, 1.9),
          stroke('M53,94 L61.5,95.3 L53,96.6 L61.5,97.9', INK, 1.9),
          fill(ell(43.5, 81.5, 3.6, 2.6), '#F783AC'),
          fill(ell(56.5, 81.5, 3.6, 2.6), '#F783AC'),
        ],
      }),
  },
  {
    id: 'beam',
    pack: 'everyday',
    name: 'Beam',
    power: 'Torch light',
    stage: '#22303F',
    color: '#FFB020',
    skin: '#868E96',
    faceY: 43,
    draw: (s) => {
      const lit = glow(s);
      return person({
        ...s,
        skin: SKIN.light,
        suit: '#FF922B',
        glove: '#868E96',
        boot: '#495057',
        belt: '#495057',
        back: lit >= 0.5 ? rays(['M50,8.5 L50,4', 'M39.5,10.5 L37,6.5', 'M60.5,10.5 L63,6.5']) : [],
        hairBack: [
          ...limb('M30.5,45 C27,52 27,58 29,64', '#E8590C', 5.5),
          ...limb('M69.5,45 C73,52 73,58 71,64', '#E8590C', 5.5),
          inked(circ(29.2, 65.5, 2.8), '#FFD43B', 2),
          inked(circ(70.8, 65.5, 2.8), '#FFD43B', 2),
        ],
        hair: [
          inked('M28,41 C27,34 30,31 35,30 L65,30 C70,31 73,34 72,41 C68,37 60,35.5 50,35.5 C40,35.5 32,37 28,41 Z', '#E8590C', 3),
          inked('M26.5,36 C24.5,19 38,12 50,12 C62,12 75.5,19 73.5,36 Z', '#1C7ED6'),
          inked(rrect(23.5, 33, 53, 5.6, 2.8), '#1864AB', 3),
          inked(circ(50, 24, 6.4), '#DEE2E6', 2.6),
          fill(circ(50, 24, 3.7), mix('#868E96', '#FFE873', lit * 1.3)),
        ],
        chest: [stroke('M40,61.5 L60,79.5', INK, 5.4), stroke('M40,61.5 L60,79.5', '#D9B37A', 2.8)],
        face: { blush: true },
        front: [fill(circ(36.5, 49.5, 0.9), '#D9905A'), fill(circ(39, 51.2, 0.9), '#D9905A'), fill(circ(63.5, 49.5, 0.9), '#D9905A'), fill(circ(61, 51.2, 0.9), '#D9905A')],
      });
    },
  },
  {
    id: 'puff',
    pack: 'everyday',
    name: 'Puff',
    power: 'Steam power',
    stage: '#9A6700',
    color: '#4C6EF5',
    skin: '#A0603A',
    faceY: 43,
    draw: (s) =>
      person({
        ...s,
        skin: SKIN.deep,
        suit: '#4C6EF5',
        sleeve: '#FFF3D6',
        glove: '#A0603A',
        boot: '#6B4226',
        back: awake(s) ? [inked(circ(41, 12, 3.7), '#F1F3F5', 2.2), inked(circ(49.5, 8.5, 4.3), '#F1F3F5', 2.2), inked(circ(57.5, 12.5, 3.3), '#F1F3F5', 2.2)] : [],
        hairBack: [inked(circ(28.5, 36.5, 4.6), '#2B2233', 2.6), inked(circ(71.5, 36.5, 4.6), '#2B2233', 2.6)],
        hair: [
          inked('M29.5,31 C29.5,16 70.5,16 70.5,31 Z', '#EDF2FF'),
          stroke('M40,19.5 L39,29', '#4C6EF5', 1.7),
          stroke('M50,17.5 L50,29', '#4C6EF5', 1.7),
          stroke('M60,19.5 L61,29', '#4C6EF5', 1.7),
          inked('M26.5,30 L73.5,30 L77,35.5 Q50,31.5 23,35.5 Z', '#364FC7', 3),
        ],
        chest: [
          fill(circ(42.5, 72, 1.5), '#FFD43B'),
          fill(circ(57.5, 72, 1.5), '#FFD43B'),
          inked('M40.5,58.5 L59.5,58.5 L50,68.5 Z', '#F03E3E', 2.4),
        ],
        front: [fill(ell(63.5, 50.5, 3.2, 1.8), '#2B2233', { op: 0.28 })],
        face: { blush: false },
      }),
  },
  {
    id: 'mocha',
    pack: 'everyday',
    name: 'Mocha',
    power: 'Coffee kick',
    stage: '#087F8C',
    color: '#A9744F',
    skin: '#FFF3D6',
    faceY: 43,
    draw: (s) =>
      person({
        ...s,
        pose: 'up',
        skin: SKIN.brown,
        suit: '#8B5E3C',
        glove: '#FFF3D6',
        belt: '#FFF3D6',
        cape: '#FFE8C2',
        hair: [
          inked(
            'M28,39 C23,26 33,15 45,15.5 C46,9 57,8 60,14 C70,14.5 78,26 72,39 C68,31 60,28 52,30 C44,32 36,29 28,39 Z',
            '#FFF3D6'
          ),
          stroke('M38,25 C44,19.5 55,20 59,25.5', '#E3CC9C', 2.4),
          stroke('M48,13.5 C50,11 54,11.5 54,14.5', '#E3CC9C', 2.2),
        ],
        chest: [inked(ell(50, 67.5, 3.9, 5.1), '#FFF3D6', 1.6), stroke('M50.6,63 Q48,67.5 50.6,72', INK, 1.3)],
        front: s.peek
          ? []
          : [
              ...(awake(s) ? [stroke('M80,35.5 q-2.6,-2.6 0,-5.2 q2.6,-2.6 0,-5.2', INK, 1.8)] : []),
              inked('M74,39 L86.5,39 L84.8,51.5 L75.7,51.5 Z', '#FFFFFF', 2.4),
              fill('M74.9,43.5 L85.9,43.5 L85.3,47.8 L75.5,47.8 Z', '#C68B5F'),
              inked(rrect(72.8, 36.6, 14.9, 3.6, 1.6), '#FFF3D6', 2.2),
            ],
      }),
  },
  {
    id: 'clink',
    pack: 'everyday',
    name: 'Clink',
    power: 'Magnet pull',
    stage: '#3F37C9',
    color: '#12B886',
    skin: '#343A40',
    faceY: 43,
    draw: (s) => {
      const bits = awake(s)
        ? [
            inked(hexagon(12.5, 45, 4.6), '#CED4DA', 1.9),
            fill(circ(12.5, 45, 1.6), INK),
            inked(rrect(84.5, 25, 7, 3.6, 1.2), '#CED4DA', 1.8),
            inked(rrect(86.6, 28, 2.8, 7.5, 1), '#CED4DA', 1.8),
            stroke('M86,56 L86,64 a2.2,2.2 0 0 0 4.4,0 L90.4,57.5 a1.2,1.2 0 0 0 -2.4,0 L88,63', INK, 1.5),
          ]
        : [];
      return person({
        ...s,
        skin: SKIN.light,
        suit: '#12B886',
        glove: '#343A40',
        belt: '#F03E3E',
        cape: '#343A40',
        back: bits,
        ears: false,
        hair: [
          inked('M28,40 C25,24 36,14.5 47,15.5 L51.5,9 L55,15.5 C66,15.5 76,25 72,40 C68,32 60,28.5 52,30 C44,31.5 34,30.5 28,40 Z', '#FFD43B'),
          stroke('M26.5,45 C21,8 79,8 73.5,45', INK, 11.6),
          stroke('M26.5,45 C21,8 79,8 73.5,45', '#F03E3E', 7.2),
          stroke('M26.5,45 L26,40', '#DEE2E6', 7.2),
          stroke('M73.5,45 L74,40', '#DEE2E6', 7.2),
        ],
        chest: [stroke('M46.4,64.5 L46.4,68.5 A3.6,3.6 0 0 0 53.6,68.5 L53.6,64.5', '#FFFFFF', 2.5)],
        face: { wear: 'domino', wearColor: '#343A40' },
      });
    },
  },
];
