// Ofise konabilen eşyaların kataloğu: çizim, boyut, fiyat, üzerinde durulan yerler.
// Zemin eşyası (0,0) köşesinden +gx yönüne `size` kare kaplar; çevrilince ayna görüntüsü çizilir.
const SOFA_COLORS = ['#d9694f', '#3f8f94', '#e0a63a', '#7a63b8', '#5f9e62', '#5b6785'];
const FABRICS = [...SOFA_COLORS, '#d98aa8', '#efe6d6'];

/** Kutunun sol-aşağı bakan yüzüne yatırılmış düz alan. */
const face = (c, color, gx, gy, z, w, h) => poly(c, color, [iso(gx, gy, z), iso(gx + w, gy, z), iso(gx + w, gy, z + h), iso(gx, gy, z + h)]);
const onCenter = (draw) => (c, ...rest) => { c.translate(0, 8); draw(c, ...rest); };
const front = (dx, dy = 1.5) => ({ kind: 'play', dx, dy, facing: 'NE', outside: true });

const leafy = (tall) => onCenter((c) => {
  rect(c, '#b5603c', -6, -10, 13, 10); rect(c, '#8f4a2e', 3, -10, 4, 10); rect(c, '#cf7650', -7, -12, 15, 3);
  const leaf = (x, y, w, h, i) => rect(c, ['#3f8a4c', '#56a85e', '#76c777'][i], x, y, w, h);
  leaf(-2, -24 - tall * 10, 4, 14 + tall * 10, 0); leaf(-9, -24, 6, 7, 1); leaf(-11, -29 - tall * 4, 5, 7, 2);
  leaf(4, -26, 6, 8, 0); leaf(7, -31 - tall * 5, 5, 8, 1); leaf(-4, -32 - tall * 14, 8, 9, 2);
});

const sofaHalf = (end) => (c, color) => {
  box(c, color, 0.1, 0, 0, 1.4, 0.35, 17); box(c, color, 0.1, 0.3, 0, 1.4, 0.75, 6, [1.22, 0.9, 0.7]);
  box(c, color, end === 'left' ? 0.1 : 1.3, 0.1, 0, 0.2, 0.95, 11);
};

const BULBS = [[-10, 10], [-3, 14], [6, 11], [10, 15], [-7, 21], [2, 23], [7, 26], [-4, 31], [3, 35], [-1, 42]];
/** Ağacın ampulleri ve yıldızı; `halo` gece çevrelerine ışık ekler. */
function treeLights(c, f, halo) {
  BULBS.forEach(([x, y], i) => {
    const color = (i + f) % 2 ? ['#ffd257', '#ff6b5e', '#8ec9e8'][i % 3] : '#fff6cf';
    if (halo) { c.globalAlpha = (i + f) % 2 ? 0.5 : 0.25; rect(c, color, x - 1, -y, 4, 2); rect(c, color, x, -y - 1, 2, 4); c.globalAlpha = 1; }
    rect(c, color, x, -y, 2, 2);
  });
  if (halo) { c.globalAlpha = 0.35; rect(c, '#ffd257', -5, -53, 11, 4); rect(c, '#ffd257', -3, -56, 7, 10); c.globalAlpha = 1; }
  rect(c, '#ffd257', -1, -54, 3, 6); rect(c, '#ffd257', -3, -52, 7, 2);
  if (halo) rect(c, '#fff6cf', -1, -52, 3, 2);
}

const CATALOG = {
  // ---- dinlenme
  sofa: {
    name: 'Koltuk', price: 250, size: [3, 1], tall: 20, colors: FABRICS, turns: true,
    parts: [{ draw: sofaHalf('left'), dx: 0, depth: 1 }, { draw: sofaHalf('right'), dx: 1.4, depth: 2.4 }],
    spots: [{ kind: 'seat', dx: 0.8, dy: 0.55, facing: 'SW', lift: 1 }, { kind: 'seat', dx: 2.2, dy: 0.55, facing: 'SW', lift: 1, late: true }],
  },
  bean: {
    name: 'Puf', price: 120, size: [1, 1], tall: 20, colors: FABRICS,
    draw: onCenter((c, color) => [[-10, -4, 21, 6], [-12, -8, 25, 7], [-10, -12, 21, 5], [-6, -15, 13, 4]]
      .forEach(([x, y, w, h], i) => rect(c, shade(color, [0.75, 0.9, 1.05, 1.2][i]), x, y + 2, w, h))),
    spots: [{ kind: 'seat', dx: 0.5, dy: 0.5, facing: 'SW', lift: 3, over: 0.1 }],
  },
  counter: {
    name: 'Kahve tezgâhı', price: 400, size: [5, 1], tall: 34, turns: true,
    draw(c) {
      box(c, '#e8dcc8', 0, 0, 0, 5, 0.85, 14); box(c, '#7a5a48', -0.05, 0, 14, 5.1, 0.95, 2);
      for (let i = 1; i < 5; i++) { const p = iso(i, 0.85); rect(c, '#c7b89f', p.x, p.y - 12, 1, 11); }
      box(c, '#c8453a', 0.5, 0.15, 16, 0.9, 0.55, 13); const m = iso(0.7, 0.7, 24); rect(c, INK, m.x, m.y + 2, 8, 5); rect(c, '#ffe08a', m.x + 1, m.y, 2, 1);
      for (let i = 0; i < 3; i++) { const p = iso(1.9 + i * 0.3, 0.45, 16); rect(c, '#fff', p.x, p.y - 4, 4, 4); }
      box(c, '#f3e6d0', 3.1, 0.25, 16, 0.7, 0.45, 2); const k = iso(3.35, 0.45, 19); rect(c, '#b8743c', k.x - 2, k.y - 1, 4, 2); rect(c, '#b8743c', k.x + 3, k.y + 1, 4, 2);
      box(c, '#8ec9e8', 4.2, 0.2, 16, 0.4, 0.4, 12);
    },
    spots: [0, 1, 2, 3].map((i) => ({ kind: 'coffee', dx: 0.4 + i * 1.4, dy: 1.6 + (i % 2) * 0.5, facing: i % 2 ? 'SW' : 'SE', outside: true })),
  },
  cooler: {
    name: 'Su sebili', price: 80, size: [1, 1], tall: 32,
    draw(c) { box(c, '#eef0f2', 0.25, 0.25, 0, 0.5, 0.5, 15); box(c, '#8ec9e8', 0.3, 0.3, 15, 0.4, 0.4, 11); face(c, '#3f8fd2', 0.35, 0.75, 9, 0.12, 2); face(c, '#e4573d', 0.55, 0.75, 9, 0.12, 2); },
    spots: [{ kind: 'coffee', dx: 0.5, dy: 1.5, facing: 'SW', outside: true }],
  },
  // ---- bitki
  plant: { name: 'Saksı çiçeği', price: 30, size: [1, 1], tall: 40, draw: leafy(0) },
  cactus: { name: 'Kaktüs', price: 50, size: [1, 1], tall: 54, draw: leafy(1) },
  palm: {
    name: 'Palmiye', price: 90, size: [1, 1], tall: 58,
    draw: onCenter((c) => {
      rect(c, '#e9e4da', -6, -9, 13, 9); rect(c, '#c9c0b0', 3, -9, 4, 9);
      for (let i = 0; i < 9; i++) rect(c, i % 2 ? '#8a5f42' : '#a5714a', -1 + (i >> 2), -13 - i * 4, 4, 4);
      [[-14, -44, 13, 3, 1], [-17, -42, 5, 6, 0], [4, -45, 13, 3, 1], [14, -43, 5, 7, 0], [-9, -51, 9, 4, 2], [-12, -49, 4, 5, 1], [4, -52, 8, 4, 2], [10, -50, 4, 5, 1], [-1, -54, 5, 10, 2]]
        .forEach(([x, y, w, h, k]) => rect(c, ['#3f8a4c', '#56a85e', '#76c777'][k], x, y, w, h));
    }),
  },
  tree: {
    name: 'Yılbaşı ağacı', price: 200, size: [1, 1], tall: 60, frames: 2,
    draw: onCenter((c, _, f) => {
      rect(c, '#8f4a2e', -2, -8, 5, 7); rect(c, '#c8452f', -7, -4, 15, 5);
      [[-14, 13], [-11, 24], [-8, 34], [-4, 43]].forEach(([x, y], i) => { rect(c, '#2f7a45', x, -y, 1 - 2 * x, 7); rect(c, '#46985c', x + 2, -y - 5, -3 - 2 * x, 6); if (!i) rect(c, '#256338', x, -y + 5, 29, 2); });
      treeLights(c, f, false);
    }),
    lit: onCenter((c, f) => treeLights(c, f, true)),
  },
  // ---- eşya
  lamp: {
    name: 'Ayaklı lamba', price: 100, size: [1, 1], tall: 50, glow: [0, -30, 40, '#ffcf73', 0.45],
    draw: onCenter((c) => { rect(c, '#3e3a4c', -5, -3, 11, 3); rect(c, '#3e3a4c', 0, -32, 1, 30); rect(c, '#ffe08a', -5, -44, 11, 5); rect(c, '#f6c65c', -7, -39, 15, 7); rect(c, '#fff6cf', -5, -39, 4, 6); }),
  },
  books: {
    name: 'Kitaplık', price: 150, size: [2, 1], tall: 42, turns: true,
    draw(c) {
      box(c, '#a5714a', 0.05, 0.2, 0, 1.9, 0.6, 38);
      for (let row = 0; row < 3; row++) {
        face(c, '#5d3d2b', 0.17, 0.8, 3 + row * 12, 1.66, 10);
        for (let i = 0; i < 10; i++) { const n = (i * 3 + row * 5) % 7; if (n !== 6) face(c, SHIRT[n], 0.2 + i * 0.16, 0.8, 3 + row * 12, 0.13, 6 + (n % 4)); }
      }
    },
  },
  tv: {
    name: 'Televizyon', price: 450, size: [2, 1], tall: 32, turns: true, frames: 4, glow: [7, -5, 26, '#8fb4ff', 0.25],
    draw(c, _, f) {
      box(c, '#6b4a3a', 0.1, 0.25, 0, 1.8, 0.5, 6); box(c, '#34313f', 0.15, 0.45, 8, 1.7, 0.12, 20); box(c, '#34313f', 0.85, 0.4, 6, 0.3, 0.2, 2);
      face(c, '#5aa9e6', 0.22, 0.57, 10, 1.56, 16); face(c, '#6cc070', 0.22, 0.57, 10, 1.56, 5); face(c, '#ffd257', 0.3 + f * 0.3, 0.57, 13, 0.22, 5); face(c, '#fff', 1.3 - f * 0.1, 0.57, 21, 0.3, 2);
    },
  },
  aquarium: {
    name: 'Akvaryum', price: 350, size: [2, 1], tall: 34, turns: true, frames: 4, glow: [4, -4, 24, '#7fd8ff', 0.3],
    draw(c, _, f) {
      box(c, '#5b5148', 0.1, 0.2, 0, 1.8, 0.6, 10); box(c, '#5ab4dc', 0.15, 0.25, 10, 1.7, 0.5, 16); box(c, '#3e3a4c', 0.1, 0.2, 26, 1.8, 0.6, 2);
      face(c, '#79cdee', 0.18, 0.75, 11, 1.64, 14); face(c, '#e8cf94', 0.18, 0.75, 11, 1.64, 2);
      face(c, '#3f9e62', 0.35, 0.75, 13, 0.08, 7 + (f % 2)); face(c, '#3f9e62', 1.55, 0.75, 13, 0.08, 9 - (f % 2));
      const fish = (color, x, z, dir) => { face(c, color, x, 0.75, z, 0.18, 3); face(c, shade2(color, 0.8), x - dir * 0.08 + (dir < 0 ? 0.1 : 0), 0.75, z, 0.07, 2); };
      fish('#ff8a3d', 0.5 + f * 0.14, 18, 1); fish('#ffd257', 1.3 - f * 0.12, 15, -1);
    },
  },
  arcade: {
    name: 'Atari makinesi', price: 600, size: [1, 1], tall: 44, turns: true, frames: 4, colors: ['#7a4bc0', '#c8453a', '#2f7fbd', '#2fa08c'], glow: [-4, -14, 24, '#ff8ff0', 0.35],
    draw(c, color, f) {
      box(c, color, 0.12, 0.15, 0, 0.76, 0.6, 38); box(c, '#ffd257', 0.12, 0.3, 32, 0.76, 0.5, 6);
      face(c, '#17131f', 0.2, 0.75, 18, 0.6, 13); [0, 1, 2].forEach((i) => face(c, ['#8ff3e0', '#ff7bb0', '#ffe08a'][(i + f) % 3], 0.26 + i * 0.17, 0.75, 21 + ((i + f) % 3) * 3, 0.1, 2));
      box(c, '#34313f', 0.12, 0.7, 12, 0.76, 0.22, 3); const stick = iso(0.3, 0.8, 15); rect(c, '#e4573d', stick.x, stick.y - 4, 2, 4);
    },
    spots: [front(0.5)],
  },
  pong: {
    name: 'Masa tenisi', price: 900, size: [3, 2], tall: 22, turns: true, needs: 2, rests: true,
    draw(c, _, busy) {
      [[0.2, 0.2], [2.7, 0.2], [0.2, 1.7], [2.7, 1.7]].forEach(([x, y]) => box(c, '#4b4a5e', x, y, 0, 0.1, 0.1, 10));
      box(c, '#2f8a6b', 0, 0.05, 10, 3, 1.85, 2);
      const line = (x, y, w, d) => poly(c, '#eafff2', [iso(x, y, 12), iso(x + w, y, 12), iso(x + w, y + d, 12), iso(x, y + d, 12)]);
      line(0, 0.05, 3, 0.08); line(0, 1.82, 3, 0.08); line(0, 0.95, 3, 0.05); line(0, 0.05, 0.07, 1.85); line(2.93, 0.05, 0.07, 1.85);
      box(c, '#f1ece2', 1.47, 0, 12, 0.06, 1.95, 4);
      if (busy) return; // raketler oyuncuların elinde, topu games.js çizer
      for (const [x, y] of [[0.5, 1.2], [2.3, 0.6]]) { const p = iso(x, y, 12); rect(c, '#d8412f', p.x - 2, p.y - 2, 5, 3); rect(c, '#d8412f', p.x - 1, p.y - 3, 3, 5); rect(c, '#8a4f35', p.x + 3, p.y, 3, 1); }
      const ball = iso(0.9, 1.4, 12); rect(c, '#ffb545', ball.x, ball.y - 2, 2, 2);
    },
    spots: [{ kind: 'pong', dx: -0.5, dy: 1, facing: 'SE', outside: true }, { kind: 'pong', dx: 3.5, dy: 1, facing: 'NW', outside: true }],
  },
  piano: {
    name: 'Piyano', price: 1000, size: [2, 1], tall: 30, turns: true, colors: ['#34313f', '#8a4f35', '#f1ece2'],
    draw(c, color) {
      box(c, color, 0.05, 0.15, 0, 1.9, 0.45, 24, [1.3, 1, 0.75]); box(c, color, 0.05, 0.55, 8, 1.9, 0.35, 3, [1.3, 1, 0.75]);
      poly(c, '#fffdf6', [iso(0.12, 0.62, 11), iso(1.88, 0.62, 11), iso(1.88, 0.86, 11), iso(0.12, 0.86, 11)]);
      for (let i = 0; i < 9; i++) { const k = iso(0.25 + i * 0.18, 0.66, 11); rect(c, INK, k.x - 1, k.y, 2, 1); }
      face(c, '#fffdf6', 0.75, 0.6, 14, 0.5, 7);
    },
    spots: [front(1)],
  },
  cat: {
    name: 'Ofis kedisi', price: 1500, size: [1, 1], tall: 20, turns: true, frames: 2, colors: ['#e8954a', '#5b5a70', '#efe6d6', '#8a6a52'],
    draw: onCenter((c, color, f) => {
      rect(c, '#8f5b6e', -12, -5, 25, 6); rect(c, '#b57a8e', -10, -7, 21, 5); rect(c, '#8f5b6e', -9, 0, 19, 2);
      rect(c, color, -7, -11 - f, 14, 8 + f); rect(c, shade(color, 0.82), 4, -10 - f, 3, 7 + f); rect(c, shade(color, 1.2), -4, -11 - f, 7, 1);
      rect(c, color, -10, -11, 7, 7); rect(c, color, -10, -13, 2, 2); rect(c, color, -5, -13, 2, 2);
      rect(c, INK, -9, -8, 2, 1); rect(c, INK, -6, -8, 2, 1); rect(c, '#ff9fb2', -7, -7, 1, 1);
      rect(c, shade(color, 0.82), 6, -5 - f, 4, 2);
    }),
  },
  trophy: {
    name: 'Altın kupa', price: 3000, size: [1, 1], tall: 44, glow: [0, -14, 18, '#ffe08a', 0.3],
    draw(c) {
      box(c, '#d8d2c8', 0.2, 0.2, 0, 0.6, 0.6, 14); c.translate(0, -6);
      rect(c, '#b8862c', -4, -3, 9, 3); rect(c, '#e0a63a', -1, -8, 3, 6); rect(c, '#ffd257', -6, -20, 13, 9); rect(c, '#ffd257', -4, -12, 9, 4); rect(c, '#e0a63a', 4, -20, 3, 9);
      rect(c, '#ffd257', -9, -19, 3, 2); rect(c, '#ffd257', -9, -17, 1, 4); rect(c, '#e0a63a', 7, -19, 3, 2); rect(c, '#e0a63a', 9, -17, 1, 4); rect(c, '#fff6cf', -4, -18, 2, 5);
    },
  },
  // ---- duvar
  board: { name: 'Canlı pano', price: 80, wall: 62, z: 56, opensRecords: true, screen: true, flat: () => liveBoardFlat() },
  shelf: { name: 'Kupa rafı', price: 80, wall: 60, z: 50, opensRecords: true, flat: () => shelfFlat() },
  poster: { name: 'Afiş', price: 40, wall: 18, z: 46, flat: () => posterFlat(0) },
  catposter: { name: 'Kedi posteri', price: 40, wall: 18, z: 46, flat: () => posterFlat(1) },
  clock: { name: 'Saat', price: 60, wall: 15, z: 52, flat: (hour) => clockFlat(hour) },
  dart: {
    name: 'Dart tahtası', price: 120, wall: 19, z: 42, throws: true,
    flat: () => flat(19, 19, (c) => {
      const ring = (color, r) => { for (let y = -r; y <= r; y++) { const half = Math.round(Math.sqrt(r * r - y * y)); rect(c, color, 9 - half, 9 + y, half * 2 + 1, 1); } };
      ring(INK, 9); ring('#f1ece2', 8); ring('#2f8a6b', 6); ring('#f1ece2', 5); ring('#c8452f', 3); ring('#ffd257', 1); rect(c, '#3f8fd2', 12, 5, 4, 1); rect(c, '#e4e4ee', 10, 6, 2, 1);
    }),
  },
  painting: {
    name: 'Manzara tablosu', price: 180, wall: 36, z: 48,
    flat: () => flat(36, 24, (c) => {
      rect(c, '#a5714a', 0, 0, 36, 24); rect(c, '#ffc58f', 2, 2, 32, 20); rect(c, '#ff9d62', 2, 8, 32, 5); rect(c, '#fff3b0', 22, 5, 6, 6);
      for (let i = 0; i < 9; i++) { rect(c, '#7a63b8', 4 + i, 14 - i, 18 - i * 2, 1); rect(c, '#5a4a86', 14 + i, 16 - i, 18 - i * 2, 1); }
      rect(c, '#3f8f94', 2, 16, 32, 6); rect(c, '#8ec9e8', 6, 18, 9, 1); rect(c, '#8ec9e8', 20, 20, 8, 1);
    }),
  },
  neon: {
    name: 'Neon tabela', price: 500, wall: 46, z: 48, glow: '#ff7bd0',
    flat: () => flat(46, 20, (c) => {
      rect(c, '#2a2140', 0, 0, 46, 20); rect(c, '#ff7bd0', 1, 1, 44, 1); rect(c, '#ff7bd0', 1, 18, 44, 1); rect(c, '#ff7bd0', 1, 1, 1, 18); rect(c, '#ff7bd0', 44, 1, 1, 18);
      const letters = { S: ['111', '100', '111', '001', '111'], H: ['101', '101', '111', '101', '101'], I: ['1', '1', '1', '1', '1'], P: ['111', '101', '111', '100', '100'], T: ['111', '010', '010', '010', '010'] };
      let x = 5;
      for (const ch of 'SHIPIT') { letters[ch].forEach((row, y) => [...row].forEach((on, i) => { if (on === '1') rect(c, '#8ff3e0', x + i * 2, 5 + y * 2, 2, 2); })); x += letters[ch][0].length * 2 + (ch === 'P' ? 4 : 1); }
    }),
  },
};

/** Eşyanın sprite'ı; (ox, oy) eşyanın arka köşesidir. */
function itemSprite(kind, color, frame, turn, part) {
  const entry = CATALOG[kind], [w, d] = entry.size;
  return sprite(`i:${kind}:${part ?? ''}:${color}:${frame}:${turn}`, (w + d) * 16 + 32, entry.tall + (w + d) * 8 + 16, d * 16 + 16, entry.tall + 8, (c) => {
    mirrorTones = turn;
    (part === undefined ? entry : entry.parts[part]).draw(c, color, frame);
    mirrorTones = false;
  });
}

/** Çizilecek parçalar, derinlikleriyle. Uzun eşya, önünden ve arkasından geçilsin diye dilimlenir. */
function itemDraws({ kind, color, turn, x, y, busy }, frame) {
  const entry = CATALOG[kind], [w, d] = entry.size;
  const f = entry.rests ? +!!busy : entry.frames ? frame % entry.frames : 0;
  if (entry.parts) {
    return entry.parts.map((part, i) => ({ depth: x + y + part.depth, run(c) {
      const p = turn ? iso(x, y + part.dx) : iso(x + part.dx, y);
      stamp(c, itemSprite(kind, color, f, turn, i), p.x, p.y, turn);
    } }));
  }
  const art = itemSprite(kind, color, f, turn), at = iso(x, y);
  return Array.from({ length: w }, (_, i) => ({ depth: x + y + i + (1 + d) / 2, run(c) {
    const from = i ? (i - d) * 16 : -art.ox, to = i === w - 1 ? art.canvas.width - art.ox : (i + 1 - d) * 16;
    c.save();
    c.translate(at.x, at.y);
    if (turn) c.scale(-1, 1);
    c.drawImage(art.canvas, art.ox + from, 0, to - from, art.canvas.height, from, -art.oy, to - from, art.canvas.height);
    c.restore();
  } }));
}

// ---------------------------------------------------------------- duvar kâğıdı, zemin, halı, bölme

const plain = (main) => (c, w, h) => rect(c, main, 0, 0, w, h);
const STYLES = {
  wall: {
    title: 'Duvar',
    options: {
      krem: { name: 'Krem', price: 0, paint: plain('#e6d3b8') },
      nane: { name: 'Nane', price: 0, paint: plain('#bfe0cc') },
      gok: { name: 'Gök mavisi', price: 0, paint: plain('#b9d6ea') },
      gul: { name: 'Gül kurusu', price: 0, paint: plain('#e8bfc0') },
      lila: { name: 'Lila', price: 0, paint: plain('#cfc3e6') },
      gece: { name: 'Gece mavisi', price: 80, paint: plain('#4d5a86') },
      cizgi: { name: 'Çizgili', price: 150, paint(c, w, h) { rect(c, '#f3e6cf', 0, 0, w, h); for (let x = 0; x < w; x += 16) rect(c, '#e2b98f', x, 0, 8, h); } },
      puan: { name: 'Puantiyeli', price: 150, paint(c, w, h) { rect(c, '#f2cfc4', 0, 0, w, h); for (let y = 4, r = 0; y < h; y += 8, r++) for (let x = r % 2 ? 4 : 12; x < w; x += 16) rect(c, '#fff4ea', x, y, 3, 3); } },
      tugla: { name: 'Tuğla', price: 300, paint(c, w, h) { rect(c, '#d9b9a0', 0, 0, w, h); for (let y = 0, r = 0; y < h; y += 6, r++) for (let x = r % 2 ? -7 : 0, i = 0; x < w; x += 14, i++) rect(c, ['#b9654a', '#c27253', '#ad5b43'][(i * 7 + r * 3) % 3], x, y, 13, 5); } },
      lambri: { name: 'Ahşap lambri', price: 300, paint(c, w, h) { rect(c, '#e9dcc4', 0, 0, w, h); rect(c, '#a5714a', 0, h - 28, w, 28); rect(c, '#8a5a3a', 0, h - 29, w, 2); for (let x = 0; x < w; x += 10) rect(c, '#8a5a3a', x, h - 27, 1, 27); } },
    },
  },
  floor: {
    title: 'Zemin',
    options: {
      mese: { name: 'Meşe parke', price: 0, planks: ['#d8a26c', '#d39b64', '#dcaa76', '#cf9660'], line: '#bf8653' },
      ceviz: { name: 'Ceviz parke', price: 0, planks: ['#8f6246', '#885b40', '#976a4c', '#82563c'], line: '#6f4833' },
      gri: { name: 'Gri parke', price: 0, planks: ['#b9b4ac', '#b2ada5', '#c1bcb4', '#aca79f'], line: '#98938b' },
      hali: { name: 'Ofis halısı', price: 120, planks: ['#7d8aa6', '#7986a2', '#818eaa', '#7784a0'], line: '#717e99' },
      dama: { name: 'Dama', price: 250, checks: ['#f1ece2', '#5b6785'] },
      mermer: { name: 'Mermer', price: 500, checks: ['#f4f1ec', '#e3dfd9'], line: '#cfc9c1' },
    },
  },
  rug: {
    title: 'Halı',
    options: {
      deniz: { name: 'Deniz', price: 0, colors: ['#2f6f78', '#3d8790'] },
      kiremit: { name: 'Kiremit', price: 0, colors: ['#9c4433', '#bb5b45'] },
      hardal: { name: 'Hardal', price: 0, colors: ['#b0812a', '#d1a043'] },
      mor: { name: 'Mor', price: 0, colors: ['#574789', '#7260a8'] },
      yok: { name: 'Halısız', price: 0 },
      cizgili: { name: 'Çizgili', price: 150, colors: ['#f1ece2', '#d9694f', '#f1ece2'] },
      saray: { name: 'Saray', price: 400, colors: ['#7c2f3a', '#a63f45', '#e0a63a'] },
    },
  },
  divider: {
    title: 'Bölme',
    options: {
      cicek: { name: 'Çiçeklik', price: 0, wood: '#a5714a' },
      yok: { name: 'Bölme yok', price: 0 },
      cam: { name: 'Cam bölme', price: 250, glass: true },
      kitap: { name: 'Alçak kitaplık', price: 200, wood: '#8f6246', books: true },
    },
  },
};

const dividerSprite = (key) => sprite(`divider:${key}`, 60, 70, 30, 46, (c) => {
  const option = STYLES.divider.options[key];
  if (option.glass) {
    box(c, '#8a93a8', 0.15, 0, 0, 0.12, 1, 3); c.globalAlpha = 0.45; box(c, '#bfe6f2', 0.17, 0, 3, 0.08, 1, 26); c.globalAlpha = 1; box(c, '#8a93a8', 0.15, 0, 29, 0.12, 1, 2);
    return;
  }
  box(c, option.wood, 0, 0, 0, 0.4, 1, option.books ? 16 : 13);
  for (let i = 0; i < (option.books ? 6 : 3); i++) {
    if (option.books) { const p = [iso(0.4, 0.95 - i * 0.15, 2), iso(0.4, 0.84 - i * 0.15, 2)], h = 8 + (i * 5) % 4; poly(c, SHIRT[(i * 3) % 8], [p[0], p[1], { x: p[1].x, y: p[1].y - h }, { x: p[0].x, y: p[0].y - h }]); }
    else { const p = iso(0.2, 0.25 + i * 0.28, 13); rect(c, ['#56a85e', '#76c777', '#3f8a4c'][i], p.x - 4, p.y - 8 + (i % 2) * 2, 7, 8); }
  }
});
