// Odanın planı: masalar, yürünebilen kareler ve sabit arka plan. Eşyaları design.js yerleştirir.
const WALL = 58;
const COFFEE_MINUTES = 3; // işi yeni biten bu kadar kahve molası verir, sonra oyuna girer

function planRoom(count) {
  const shapes = [[2, 2], [3, 2], [3, 3], [4, 3], [4, 4], [5, 4], [5, 5], [6, 5], [6, 6], [7, 6], [8, 7], [9, 8]];
  const [cols, rows] = shapes.find(([c, r]) => c * r >= count) || shapes[shapes.length - 1];
  const loungeX = 2 + cols * 4, W = loungeX + 7, D = 2 + rows * 4;
  // fixed: masaların kapladığı kareler; reserved: yürünür ama eşya konmaz; walkTo: hep ulaşılabilmesi gerekenler
  const plan = { cols, rows, loungeX, W, D, desks: [], allBench: [], allStanding: [], fixed: new Set(), reserved: new Set(), walkTo: [], door: { gx: 0.5, gy: D - 1.5 } };
  plan.reserved.add(`0,${D - 2}`).add(`0,${D - 1}`);

  for (let r = 0; r < rows; r++) {
    for (let c = 0; c < cols; c++) {
      const x = 2 + c * 4, y = 1 + r * 4;
      const n = plan.desks.length;
      plan.desks.push({
        x, y,
        seat: { kind: 'desk', key: 'desk' + n, gx: x + 0.75, gy: y + 1.5, facing: 'NE' },
        helper: { kind: 'helper', key: 'helper' + n, gx: x + 2.55, gy: y + 1.45, facing: 'NE', table: { x: x + 2.05, y } },
      });
      // Çok robot olunca masasız kalanlar koridorda durur.
      [0.5, 1.7, 2.9].forEach((dx, i) => plan.allStanding.push({ kind: 'floor', key: `floor${n}-${i}`, gx: x + dx, gy: y + 2.6, facing: 'SW' }));
      for (let i = 0; i < 3; i++) { plan.fixed.add(`${x + i},${y}`); plan.reserved.add(`${x + i},${y + 1}`); }
      plan.walkTo.push(`${x},${y + 1}`, `${x + 2},${y + 1}`);
    }
  }
  for (let i = 0; i < Math.min(8, cols * 2 - 1); i++) {
    plan.allBench.push({ kind: 'bench', key: 'bench' + i, gx: 3.5 + i * 1.6, gy: D - 0.45, facing: 'NE', table: { x: 3 + i * 1.6, y: D - 1.9 } });
  }
  return plan;
}

/** Kareler üzerinde en kısa yol; başlangıç ve hedef dolu olabilir. */
function findPath(plan, from, to) {
  const cell = (p) => [Math.max(0, Math.min(plan.W - 1, Math.floor(p.gx))), Math.max(0, Math.min(plan.D - 1, Math.floor(p.gy)))];
  const [sx, sy] = cell(from), [tx, ty] = cell(to);
  const id = (x, y) => x + ',' + y;
  const came = new Map([[id(sx, sy), null]]);
  const queue = [[sx, sy]];
  while (queue.length) {
    const [x, y] = queue.shift();
    if (x === tx && y === ty) break;
    for (const [nx, ny] of [[x, y + 1], [x + 1, y], [x, y - 1], [x - 1, y]]) {
      const key = id(nx, ny);
      if (nx < 0 || ny < 0 || nx >= plan.W || ny >= plan.D || came.has(key)) continue;
      if (plan.blocked.has(key) && !(nx === tx && ny === ty)) continue;
      came.set(key, [x, y]);
      queue.push([nx, ny]);
    }
  }
  const path = [{ gx: to.gx, gy: to.gy }];
  for (let at = came.get(id(tx, ty)); at; at = came.get(id(...at))) path.unshift({ gx: at[0] + 0.5, gy: at[1] + 0.5 });
  path.shift();
  return path.length ? path : [{ gx: to.gx, gy: to.gy }];
}

/** Zemin, duvarlar, pencereler. Yalnızca oda ya da gökyüzü değişince yeniden çizilir. */
function paintRoom(plan, hour, seconds, doorOpen) {
  const { W, D, loungeX } = plan;
  const canvas = canvasOf((W + D) * 16 + 24, (W + D) * 8 + WALL + 24);
  const c = canvas.getContext('2d');
  const origin = { x: D * 16 + 12, y: WALL + 8 };
  c.translate(origin.x, origin.y);
  const light = daylight(hour);

  // zemin kalınlığı
  const edge = (color, a, b) => poly(c, color, [iso(...a), iso(...b), iso(...b, -8), iso(...a, -8)]);
  edge('#8a5f42', [0, D], [W, D]); edge('#6f4a36', [W, D], [W, 0]);
  const floor = STYLES.floor.options[design.floor], rug = STYLES.rug.options[design.rug], wall = STYLES.wall.options[design.wall];
  for (let gy = 0; gy < D; gy++) {
    for (let gx = 0; gx < loungeX; gx++) floorTile(c, floor.checks ? floor.checks[(gx + gy) % 2] : floor.planks[hash(`f${gx >> 1},${gy}`) % 4], gx, gy);
    if (floor.line) poly(c, floor.line, [iso(0, gy), iso(loungeX, gy), iso(loungeX, gy + 0.07), iso(0, gy + 0.07)]);
  }
  // dinlenme köşesi karoları ve halı
  for (let gy = 0; gy < D; gy++) for (let gx = loungeX; gx < W; gx++) floorTile(c, (gx + gy) % 2 ? '#e9dcc6' : '#dfd0b6', gx, gy);
  rug.colors?.forEach((color, i) => floorTile(c, color, loungeX + 0.5 + i * 0.25, 2.6 + i * 0.25, 6 - i * 0.5, D - 3.2 - i * 0.5));

  // duvarlar: kâğıt düz boyanıp yatırılır, sol duvar bir ton koyudur
  const paper = (w, dark) => flat(w, WALL, (p) => { wall.paint(p, w, WALL); if (dark) { p.globalAlpha = 0.14; rect(p, '#3a2430', 0, 0, w, WALL); } });
  skew(c, paper(D * 16, true), -D * 16, D * 8 - WALL, -1);
  skew(c, paper(W * 16, false), 0, -WALL, 1);
  poly(c, '#a98867', [iso(0, 0), iso(0, D), iso(0, D, 5), iso(0, 0, 5)]);
  poly(c, '#bd9a74', [iso(0, 0), iso(W, 0), iso(W, 0, 5), iso(0, 0, 5)]);
  poly(c, '#f7ead4', [iso(0, 0, WALL), iso(W, 0, WALL), iso(W, -0.25, WALL), iso(-0.25, -0.25, WALL)]);
  poly(c, '#f7ead4', [iso(-0.25, -0.25, WALL), iso(0, 0, WALL), iso(0, D, WALL), iso(-0.25, D, WALL)]);

  // pencereler: iki duvar tek bir manzarayı paylaşır
  const sky = paintSky((W + D) * 16, hour, seconds);
  const pane = (skyX, w) => flat(w, SKY_H + 4, (p) => {
    rect(p, '#fdf6e8', 0, 0, w, SKY_H + 4);
    p.drawImage(sky, skyX, 0, w - 4, SKY_H, 2, 2, w - 4, SKY_H);
    rect(p, '#fdf6e8', (w >> 1) - 1, 0, 2, SKY_H + 4); rect(p, '#fdf6e8', 0, 14, w, 1);
  });
  const patches = [];
  // Bir şey asılan yerde pencere açılmaz.
  const bare = (side, from, to) => !plan.hung.some((h) => h.wall === side && overlaps(h.span, [from, to]));
  const windowAt = (side, at, w) => {
    if (!(side === 'L' ? bare('L', at - w / 16, at) : bare('R', at, at + w / 16))) return false;
    hang(c, pane((side === 'L' ? D - at : D + at) * 16, w), side, at, 50);
    return true;
  };
  for (let gy = D - 5.5; gy >= 3; gy -= 4) if (windowAt('L', gy, 40)) patches.push(['L', gy]);
  for (let gx = 1; gx < loungeX - 2; gx += 4) if (windowAt('R', gx, 44)) patches.push(['R', gx]);
  windowAt('R', loungeX + 1.6, 48);
  hang(c, doorFlat(doorOpen), 'L', D - 0.6, 42);
  plan.hung.forEach(({ item, wall: side, pos }) => hang(c, CATALOG[item.kind].flat(hour), side, pos, CATALOG[item.kind].z));

  // gündüz pencereden yere düşen ışık
  c.globalAlpha = (1 - light.lamp) * 0.16;
  for (const [side, at] of patches) {
    if (side === 'L') poly(c, '#fff6cf', [iso(0.4, at - 2.2), iso(2.6, at - 1.4), iso(2.6, at + 0.8), iso(0.4, at)]);
    else poly(c, '#fff6cf', [iso(at, 0.4), iso(at + 2.4, 0.4), iso(at + 3.2, 2.8), iso(at + 0.8, 2.8)]);
  }
  c.globalAlpha = 1;
  return { canvas, origin };
}

/** Düz çizimi duvara asar: sol duvarda sola yakın ucundan, sağ duvarda arka köşeye yakın ucundan. */
function hang(c, art, side, pos, z) {
  const p = side === 'L' ? iso(0, pos, z) : iso(pos, 0, z);
  skew(c, art, p.x, p.y, side === 'L' ? -1 : 1);
}
