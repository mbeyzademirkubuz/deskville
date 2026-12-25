// Kullanıcının ofisi: eşyaları, renkleri ve coin'i. Çizim yapmaz; yalnızca ne nerede duruyor, ona karar verir.
const WELCOME_COINS = 100;
const START = { v: 3, spent: 0, wall: 'krem', floor: 'mese', rug: 'deniz', divider: 'cicek', unlocked: [], items: [] };

/** Başlangıç eşyalarının yeri, taşınana kadar odanın boyuna göre kendiliğinden bulunur. */
const STARTERS = {
  counter: { kind: 'counter', at: (p) => ({ x: p.loungeX + 1, y: 0 }) },
  cactus0: { kind: 'cactus', at: () => ({ x: 0, y: 0 }) },
  cactus1: { kind: 'cactus', at: (p) => ({ x: p.W - 1, y: 0 }) },
  plant0: { kind: 'plant', at: (p) => ({ x: 0, y: p.D - 4 }) },
  board0: { kind: 'board', at: () => ({ wall: 'R', pos: 1 }) },
  poster0: { kind: 'poster', at: (p) => ({ wall: 'R', pos: p.loungeX - 0.75 }) },
  poster1: { kind: 'catposter', at: (p) => ({ wall: 'R', pos: p.loungeX + 5.25 }) },
  shelf0: { kind: 'shelf', at: () => ({ wall: 'L', pos: 5 }) },
  clock0: { kind: 'clock', at: (p) => ({ wall: 'L', pos: p.D - 2.75 }) },
  // Koltuklardan önce yerleşir; küçük odada son koltuk ona yer açar.
  pong0: { kind: 'pong', at: (p) => ({ x: p.loungeX + 1, y: p.D - 2 }) },
  dart0: { kind: 'dart', at: () => ({ wall: 'R', pos: 7.75 }) },
};
for (let k = 0; k < 4; k++) {
  const inside = (p, x) => (4 + 3 * k < p.D ? { x: p.loungeX + x, y: 3 + 3 * k } : null);
  STARTERS['sofa' + k] = { kind: 'sofa', color: SOFA_COLORS[k], at: (p) => inside(p, 1) };
  STARTERS['bean' + k] = { kind: 'bean', color: SOFA_COLORS[(k + 2) % 4], at: (p) => inside(p, 5) };
}

let design = startDesign();
let earnedCoins = 0;

function startDesign() {
  return { ...START, unlocked: [], staff: {}, items: Object.entries(STARTERS).map(([id, s]) => ({ id, kind: s.kind, color: s.color })) };
}

function readDesign(text) {
  if (!text) return startDesign();
  try {
    const saved = JSON.parse(text);
    if (!Array.isArray(saved.items)) throw new Error('eşya listesi yok');
    const read = { ...START, unlocked: [], staff: {}, ...saved, v: START.v };
    // Sonradan gelen hediyeler. Kullanıcının koyduğu eşyaya dokunmazlar; yerleri doluysa depoda beklerler.
    if ((saved.v || 1) < 2) read.items = [...read.items, { id: 'shelf0', kind: 'shelf' }];
    if ((saved.v || 1) < 3) {
      const gifts = ['pong', 'dart'].filter((kind) => !saved.items.some((item) => item.kind === kind)).map((kind) => ({ id: kind + '0', kind }));
      read.items = [...read.items.filter((item) => item.at), ...gifts, ...read.items.filter((item) => !item.at)];
    }
    for (const group in STYLES) if (!STYLES[group].options[read[group]]) read[group] = START[group];
    return read;
  } catch (error) {
    console.error('Ofis düzeni okunamadı', error);
    return startDesign();
  }
}

const saveDesign = () => host.send({ type: 'save', design: JSON.stringify(design) });

const balance = () => WELCOME_COINS + earnedCoins - design.spent;

// ---------------------------------------------------------------- yer hesabı

const cellKey = (x, y) => x + ',' + y;
const sizeOf = (item) => { const [w, d] = CATALOG[item.kind].size; return item.turn ? [d, w] : [w, d]; };

function cellsOf(item, { x, y }) {
  const [w, d] = sizeOf(item), cells = [];
  for (let i = 0; i < w; i++) for (let k = 0; k < d; k++) cells.push([x + i, y + k]);
  return cells;
}

/** Yer, odanın büyüyünce kaymayan ucuna göre saklanır: dinlenme köşesi kendi başından, sol duvar kapıdan. */
function toAt(plan, pos) {
  if (pos.wall === 'L') return { wall: 'L', d: plan.D - pos.pos };
  const x = pos.wall ? pos.pos : pos.x, lounge = x >= plan.loungeX;
  const at = { lounge, x: lounge ? x - plan.loungeX : x };
  return pos.wall ? { wall: 'R', ...at } : { ...at, y: pos.y };
}

function positionOf(plan, item) {
  const { at } = item;
  if (!at) return STARTERS[item.id]?.at(plan) || null;
  if (at.wall === 'L') return { wall: 'L', pos: plan.D - at.d };
  const x = at.x + (at.lounge ? plan.loungeX : 0);
  // Çalışma alanındaki eşya, oda küçülünce dinlenme köşesine taşmasın.
  if (!at.lounge && x >= plan.loungeX) return null;
  return at.wall ? { wall: 'R', pos: x } : { x, y: at.y };
}

/** Kapıdan yürüyerek ulaşılabilen kareler. */
function reachable(plan, blocked) {
  const start = [Math.floor(plan.door.gx), Math.floor(plan.door.gy)];
  const seen = new Set([cellKey(...start)]), queue = [start];
  while (queue.length) {
    const [x, y] = queue.pop();
    for (const [nx, ny] of [[x, y + 1], [x + 1, y], [x, y - 1], [x - 1, y]]) {
      const key = cellKey(nx, ny);
      if (nx < 0 || ny < 0 || nx >= plan.W || ny >= plan.D || seen.has(key) || blocked.has(key)) continue;
      seen.add(key);
      queue.push([nx, ny]);
    }
  }
  return seen;
}

const wallSpan = (item, { wall, pos }) => { const t = CATALOG[item.kind].wall / 16; return wall === 'L' ? [pos - t, pos] : [pos, pos + t]; };
const overlaps = (a, b) => a[0] < b[1] && b[0] < a[1];

/** Eşya buraya konabilir mi? Konamıyorsa nedenini döner, konabiliyorsa null. */
function whyNot(plan, item, pos) {
  if (CATALOG[item.kind].wall) {
    if (!pos.wall) return 'Bu eşya duvara asılır';
    const span = wallSpan(item, pos);
    const end = pos.wall === 'L' ? plan.D - 2.4 : plan.W - 0.1;
    if (span[0] < 0.1 || span[1] > end) return 'Duvara sığmıyor';
    return plan.hung.some((other) => other.wall === pos.wall && overlaps(span, other.span)) ? 'Burada başka bir şey asılı' : null;
  }
  const cells = cellsOf(item, pos);
  if (cells.some(([x, y]) => x < 0 || y < 0 || x >= plan.W || y >= plan.D)) return 'Odanın dışında kalıyor';
  if (cells.some(([x, y]) => plan.reserved.has(cellKey(x, y)))) return 'Burası çalışanlara ayrılmış';
  if (cells.some(([x, y]) => plan.blocked.has(cellKey(x, y)))) return 'Burası dolu';
  const blocked = new Set([...plan.blocked, ...cells.map(([x, y]) => cellKey(x, y))]);
  const reached = reachable(plan, blocked);
  return plan.walkTo.every((key) => reached.has(key)) ? null : 'Yol kapanıyor, kimse masasına geçemez';
}

/** Dart için iki yer: tahtaya yakın atış çizgisi ve sırası gelmeyenin beklediği yer. Masasında oturanı kapatmayan yer önce gelir. */
function throwSpots({ item, wall, pos }, plan, free) {
  const left = wall === 'L', half = CATALOG[item.kind].wall / 32, middle = left ? pos - half : pos + half, LINE = 1.9;
  const hides = ({ gx, gy }) => plan.desks.some(({ seat }) => {
    const down = (gx + gy - seat.gx - seat.gy) * 8;
    return down > 0 && down < 30 && Math.abs(gx - gy - seat.gx + seat.gy) * 16 < 18;
  });
  // Yakınlık ekranda göründüğü gibi ölçülür: tahta, atanın biraz yanında ve yukarısında kalır.
  const near = (cell, wish) => Math.max(cell + 0.4, Math.min(cell + 0.6, wish)), spots = [];
  for (let away = 1; away <= 4; away++) for (let side = -3; side <= 3; side++) {
    const far = away + 0.9, along = near(Math.floor(middle) + side, middle);
    const spot = { kind: 'dart', of: item.kind, game: item.id, outside: true, far, ...(left ? { gx: far, gy: along, facing: 'NW' } : { gx: along, gy: far, facing: 'NE' }) };
    if (free(spot)) spots.push({ ...spot, cost: (far - LINE) * 1.5 + Math.abs(middle - along + far - 1.2) + (hides(spot) ? 3 : 0) });
  }
  spots.sort((a, b) => a.cost - b.cost);
  // Bekleyen öne geçmez, atanın önünü de kapatmaz.
  const steps = (a, b) => Math.abs(a.gx - b.gx) + Math.abs(a.gy - b.gy) + (hides(b) ? 3 : 0);
  const waiter = (line) => spots.filter((spot) => spot.far >= line.far && Math.abs(spot.gx - spot.gy - line.gx + line.gy) * 16 > 13).sort((a, b) => steps(line, a) - steps(line, b))[0];
  const line = spots.find(waiter) || spots[0];
  return [line, line && waiter(line)].filter(Boolean).map((spot, i) => ({ ...spot, key: `${item.id}:${i}` }));
}

const TURNED = { SW: 'SE', SE: 'SW', NE: 'NW', NW: 'NE' };

/** Eşyaları odaya yerleştirir. Sığmayan eşya kaybolmaz, yer açılınca kendi yerine döner. */
function furnish(plan, exceptId) {
  plan.blocked = new Set(plan.fixed);
  if (design.divider !== 'yok') for (let y = 4; y < plan.D - 1; y++) plan.blocked.add(cellKey(plan.loungeX - 1, y));
  plan.placed = []; plan.hung = []; plan.waiting = [];
  for (const item of design.items) {
    if (!CATALOG[item.kind] || item.away || item.id === exceptId) continue;
    const pos = positionOf(plan, item);
    if (!pos || whyNot(plan, item, pos)) { plan.waiting.push(item); continue; }
    if (pos.wall) plan.hung.push({ item, ...pos, span: wallSpan(item, pos) });
    else {
      plan.placed.push({ item, kind: item.kind, color: item.color || CATALOG[item.kind].colors?.[0], turn: !!item.turn, ...pos });
      cellsOf(item, pos).forEach(([x, y]) => plan.blocked.add(cellKey(x, y)));
    }
  }

  const reached = reachable(plan, plan.blocked);
  const taken = new Set();
  const cellOf = (spot) => cellKey(Math.floor(spot.gx), Math.floor(spot.gy));
  const free = (spot) => reached.has(cellOf(spot)) && !plan.reserved.has(cellOf(spot)) && !taken.has(cellOf(spot));
  const usable = (spot) => {
    const x = Math.floor(spot.gx), y = Math.floor(spot.gy);
    if (!spot.outside) return [[x + 1, y], [x - 1, y], [x, y + 1], [x, y - 1]].some(([a, b]) => reached.has(cellKey(a, b)));
    return free(spot) && !!taken.add(cellOf(spot));
  };
  const spots = plan.placed.flatMap(({ item, kind, turn, x, y }) => (CATALOG[kind].spots || []).map((s, i) => ({
    ...s, key: `${item.id}:${i}`, of: kind, ...(!['seat', 'coffee'].includes(s.kind) && { game: item.id }), gx: x + (turn ? s.dy : s.dx), gy: y + (turn ? s.dx : s.dy), facing: turn ? TURNED[s.facing] : s.facing,
  }))).filter(usable);
  for (const hung of plan.hung) if (CATALOG[hung.item.kind].throws) spots.push(...throwSpots(hung, plan, free).filter(usable));
  plan.breaks = spots.filter((s) => s.kind !== 'seat');
  plan.games = [...new Set(spots.filter((s) => s.game).map((s) => s.game))]
    .map((id) => { const its = spots.filter((s) => s.game === id); return { id, kind: its[0].kind, needs: CATALOG[its[0].of].needs || 1, spots: its }; })
    .filter((game) => game.spots.length >= game.needs);
  // Koltukların ikinci yeri en son dolar.
  plan.seats = spots.filter((s) => s.kind === 'seat').sort((a, b) => !!a.late - !!b.late);
  const open = (spot) => reached.has(cellKey(Math.floor(spot.gx), Math.floor(spot.gy)))
    && (!spot.table || !plan.blocked.has(cellKey(Math.floor(spot.table.x + 0.5), Math.floor(spot.table.y + 0.5))));
  plan.bench = plan.allBench.filter(open);
  plan.standing = plan.allStanding.filter(open);
  return plan;
}

/** Yeni eşya için boş yer; dinlenme köşesi biraz önceliklidir. */
function findPlace(plan, item) {
  if (CATALOG[item.kind].wall) {
    for (let pos = 0.25; pos < plan.W; pos += 0.25) if (!whyNot(plan, item, { wall: 'R', pos })) return { wall: 'R', pos };
    for (let pos = plan.D; pos > 0; pos -= 0.25) if (!whyNot(plan, item, { wall: 'L', pos })) return { wall: 'L', pos };
    return null;
  }
  // Çevresi boş yerler önce gelir ki yeni eşya koltukların ve diğerlerinin önünü kapatmasın.
  const crowd = (pos) => {
    const [w, d] = sizeOf(item);
    let near = 0;
    for (let x = pos.x - 1; x <= pos.x + w; x++) for (let y = pos.y - 1; y <= pos.y + d; y++) if (plan.blocked.has(cellKey(x, y)) || plan.reserved.has(cellKey(x, y))) near++;
    // Kahve içilen, oyun oynanan yerin üstüne de konmasın.
    const stands = plan.breaks.filter((spot) => cellsOf(item, pos).some(([x, y]) => x === Math.floor(spot.gx) && y === Math.floor(spot.gy)));
    return near + stands.length * 4;
  };
  const cells = [];
  for (let x = 0; x < plan.W; x++) for (let y = 0; y < plan.D; y++) cells.push({ x, y, cost: crowd({ x, y }) * 3 + (x < plan.loungeX ? 4 : 0) + Math.abs(x - plan.loungeX - 3) / 4 });
  return cells.sort((a, b) => a.cost - b.cost).find((pos) => !whyNot(plan, item, pos)) || null;
}

// ---------------------------------------------------------------- alışveriş ve düzen

const freshId = () => 'e' + (1 + Math.max(0, ...design.items.map((item) => (/^e\d+$/.test(item.id) ? Number(item.id.slice(1)) : 0))));
const inDepot = (plan, kind) => design.items.filter((item) => item.kind === kind && (item.away || plan.waiting.includes(item)));
const ownsStyle = (group, key) => STYLES[group].options[key].price === 0 || design.unlocked.includes(`${group}:${key}`);

/** Depodan çıkarır, depoda yoksa satın alır. { item } ya da { error } döner. */
function bringItem(plan, kind) {
  const stored = inDepot(plan, kind)[0], price = CATALOG[kind].price;
  if (!stored && balance() < price) return { error: `${price - balance()} coin daha lazım` };
  const item = stored || { id: freshId(), kind, ...(CATALOG[kind].colors && { color: CATALOG[kind].colors[0] }) };
  const pos = findPlace(plan, item);
  if (!pos) return { error: 'Ofiste yer kalmadı, önce bir eşyayı depoya kaldır' };
  item.at = toAt(plan, pos);
  delete item.away;
  if (!stored) { design.items.push(item); design.spent += price; }
  return { item, bought: !stored };
}

function returnItem(item) {
  design.items = design.items.filter((other) => other !== item);
  design.spent -= CATALOG[item.kind].price;
}

function chooseStyle(group, key) {
  const { price } = STYLES[group].options[key];
  if (!ownsStyle(group, key)) {
    if (balance() < price) return { error: `${price - balance()} coin daha lazım` };
    design.spent += price;
    design.unlocked.push(`${group}:${key}`);
  }
  design[group] = key;
  return {};
}
