// Ofis sahnesi: gelen duruma göre karakterleri yerleştirir, yürütür ve çizer.
// Uygulamayla konuşma. Mac ve Windows sürümleri aynı mesajları kullanır; `?windows` Windows halini tarayıcıda gösterir.
const onWindows = !!window.chrome?.webview || new URLSearchParams(location.search).has('windows');
const host = {
  send(message) { (window.chrome?.webview ?? window.webkit?.messageHandlers?.office)?.postMessage(message); },
  canClose: !onWindows, // Windows sürümü oturum kapatamıyor
  jumpKey: onWindows ? 'Ctrl+Alt+B' : '⌃⌥B',
};

const SPEED = 3.2; // kare / saniye
const FACING = { SW: { back: false, flip: false }, SE: { back: false, flip: true }, NE: { back: true, flip: false }, NW: { back: true, flip: true } };
const STATE_COLORS = { working: '#5fd07a', waiting: '#ffb02e', background: '#6fb7ee', idle: '#a9a3b8', stuck: '#e4573d' };
const moodOf = (agent) => (agent.stuckSince ? 'stuck' : agent.state);

const view = document.getElementById('view');
const screenCtx = view.getContext('2d');
const world = canvasOf(1, 1);
let w = world.getContext('2d'); // drawLit kısa süreliğine başka tuvale çevirir

let plan = null, background = null, backgroundKey = '';
let agents = [], hovered = null, restored = false;
const actors = new Map();
const deskOf = new Map();
let monitors = [], coinDrops = [], labels = [];
let camera = { x: 0, y: 0, zoom: 2, touched: false };
const params = new URLSearchParams(location.search);
const fixedHour = params.has('hour') ? Number(params.get('hour')) : null;

const hourNow = () => { const d = new Date(); return fixedHour ?? d.getHours() + d.getMinutes() / 60; };

// ---------------------------------------------------------------- durum → yer

function assignSpots() {
  const owners = agents.filter((a) => !a.parentId);
  const present = new Set(owners.map((a) => a.id));
  for (const id of deskOf.keys()) if (!present.has(id)) deskOf.delete(id);
  const next = planRoom(Math.max(owners.length, 1));
  const resized = !plan || next.cols !== plan.cols || next.rows !== plan.rows;
  // Oda büyüyünce masalar yerinde kalır; küçülmek için iyice boşalmasını bekle.
  if (!plan || plan.desks.length < owners.length || (resized && next.desks.length * 2 <= plan.desks.length)) {
    plan = next;
    furnish(plan, held?.moved ? held.id : null);
    deskOf.forEach((desk, id) => { if (desk >= plan.desks.length) deskOf.delete(id); });
    actors.forEach((actor) => { actor.spot = null; actor.placed = false; });
    backgroundKey = '';
    camera.touched = false;
  }
  for (const agent of owners) {
    if (deskOf.has(agent.id)) continue;
    const used = new Set(deskOf.values());
    deskOf.set(agent.id, plan.desks.findIndex((_, i) => !used.has(i)));
  }

  const taken = new Set();
  // Sahibinin yanındaki yer önce kendi robotunun; sığmayanlar ortak sıraya, sonra boş kalan yanlara.
  const own = new Map();
  for (const agent of agents.filter((a) => a.parentId)) {
    const spot = plan.desks[deskOf.get(agent.parentId)]?.helper;
    if (spot && (!own.has(spot.key) || actors.get(agent.id)?.spot?.key === spot.key)) own.set(spot.key, agent.id);
  }
  own.forEach((_, key) => taken.add(key));
  const spare = [...plan.bench, ...plan.desks.map((d) => d.helper), ...plan.standing];
  const wishes = (agent) => {
    if (agent.parentId) return spare;
    if (agent.state !== 'idle') return [];
    if (Date.now() - agent.since >= COFFEE_MINUTES * 60000) return plan.seats;
    // Herkes molada başka bir şeye yönelsin: biri kahveye, biri atariye.
    const from = hash(agent.id) % (plan.breaks.length || 1);
    return [...plan.breaks.slice(from), ...plan.breaks.slice(0, from), ...plan.seats];
  };

  const goals = new Map();
  const take = (agent, spot) => { taken.add(spot.key); goals.set(agent.id, spot); };
  for (const agent of agents) {
    const helper = agent.parentId && plan.desks[deskOf.get(agent.parentId)]?.helper;
    if (helper && own.get(helper.key) === agent.id) { goals.set(agent.id, helper); continue; }
    // Yeri hâlâ uygun olan kalkmasın; boş yerler ikinci turda dağıtılır.
    const current = actors.get(agent.id)?.spot?.key;
    const same = current && !taken.has(current) && wishes(agent).find((spot) => spot.key === current);
    if (same) take(agent, same);
  }
  for (const agent of agents) {
    if (goals.has(agent.id)) continue;
    const free = wishes(agent).find((spot) => !taken.has(spot.key));
    if (free) take(agent, free);
    else goals.set(agent.id, plan.desks[deskOf.get(agent.parentId || agent.id)]?.seat || plan.desks[0].helper);
  }
  return goals;
}

function update(list) {
  const first = agents.length === 0 && actors.size === 0;
  const before = new Map(agents.map((a) => [a.id, a]));
  agents = list;
  if (restored) staff.hire(agents);
  const goals = assignSpots();
  const seen = new Set();
  for (const agent of agents) {
    seen.add(agent.id);
    let actor = actors.get(agent.id);
    if (!actor) {
      actor = { id: agent.id, gx: plan.door.gx, gy: plan.door.gy, path: [], facing: 'SE', spot: null, placed: !first };
      actors.set(agent.id, actor);
    }
    actor.agent = agent;
    actor.leaving = false;
    const goal = goals.get(agent.id);
    const moved = !actor.spot || actor.spot.key !== goal.key || actor.spot.gx !== goal.gx || actor.spot.gy !== goal.gy;
    actor.spot = goal;
    if (moved) {
      if (actor.placed) actor.path = findPath(plan, actor, goal);
      else { Object.assign(actor, { gx: goal.gx, gy: goal.gy, facing: goal.facing, path: [], placed: true }); }
    }
    const old = before.get(agent.id);
    if (old && old.state !== agent.state) {
      if (agent.state === 'waiting') sound.play('waiting');
      else if (agent.state === 'idle') sound.play('done');
    }
    if (old && !old.stuckSince && agent.stuckSince) sound.play('stuck');
  }
  for (const actor of actors.values()) {
    if (seen.has(actor.id) || actor.leaving) continue;
    if (actor.agent.parentId) sound.play('done');
    actor.leaving = true;
    actor.spot = null;
    actor.path = findPath(plan, actor, plan.door);
  }
  renderHud();
}

/** Düzen değişti: eşyaları yeniden yerleştir, yeri kayanlar yürüsün. */
function redesign() {
  if (!plan) return;
  furnish(plan, held?.moved ? held.id : null);
  backgroundKey = '';
  update(agents);
}

// ---------------------------------------------------------------- hareket

function move(actor, dt) {
  let budget = SPEED * dt;
  while (budget > 0 && actor.path.length) {
    const to = actor.path[0];
    const dx = to.gx - actor.gx, dy = to.gy - actor.gy;
    const left = Math.abs(dx) + Math.abs(dy);
    if (left < 0.001) { actor.path.shift(); continue; }
    const alongX = Math.abs(dx) > 0.001;
    const step = Math.min(budget, Math.abs(alongX ? dx : dy));
    if (alongX) { actor.gx += Math.sign(dx) * step; actor.facing = dx > 0 ? 'SE' : 'NW'; }
    else { actor.gy += Math.sign(dy) * step; actor.facing = dy > 0 ? 'SW' : 'NE'; }
    budget -= step;
  }
  if (!actor.path.length && actor.spot) actor.facing = actor.spot.facing;
  return actor.path.length > 0;
}

// ---------------------------------------------------------------- çizim

const TYPING = new Set(['code', 'terminal', 'test', 'build', 'browser', 'board', 'web', 'chart', 'design', 'generic', 'delegate']);

function poseOf(actor, tick) {
  const { agent, path, spot } = actor;
  const moving = path.length > 0;
  let facing = FACING[actor.facing];
  if (agent.parentId) return { art: robot(agent.role, Math.floor(tick / 3) % 4, facing.back, moving), ...facing };
  const look = (actor.look ||= staff.look(agent.id));
  const person2 = (pose, frame) => ({ art: person(look, pose, frame, facing.back), ...facing, pose });
  if (moving) return person2('walk', Math.floor(tick / 2) % 4);
  const phase = hash(agent.id) % 40;
  if (agent.state === 'waiting') { facing = FACING.SW; return person2('wave', Math.floor(tick / 3) % 2); }
  if (agent.state === 'background') { facing = FACING.SW; return person2('watch', 0); }
  if (agent.state === 'idle') {
    if (spot?.kind === 'coffee') return person2('coffee', (tick + phase) % 40 < 8 ? 1 : 0);
    if (spot?.kind === 'play') return person2('play', Math.floor((tick + phase) / 3) % 2);
    if (spot?.kind === 'desk') facing = FACING.SW;
    return person2('sleep', Math.floor((tick + phase) / 10) % 2);
  }
  if (TYPING.has(agent.activity)) return person2('type', Math.floor((tick + phase) / 2) % 2);
  return person2('ponder', Math.floor((tick + phase) / 8) % 2);
}

function deskScreen(agent, atDesk) {
  if (!agent || !atDesk || agent.state === 'idle') return 'off';
  if (agent.state === 'waiting') return 'waiting';
  if (agent.state === 'background') return 'build';
  return SCREENS[agent.activity] ? agent.activity : 'generic';
}

function drawWorld(tick) {
  const hour = hourNow();
  const light = daylight(hour);
  const doorOpen = [...actors.values()].some((a) => a.path.length && Math.abs(a.gx - plan.door.gx) + Math.abs(a.gy - plan.door.gy) < 1.6);
  const key = [plan.cols, plan.rows, Math.round(hour * 20), Math.floor(tick / 20), doorOpen].join();
  if (key !== backgroundKey) { background = paintRoom(plan, hour, tick / 10, doorOpen); backgroundKey = key; }
  const { canvas, origin } = background;
  if (world.width !== canvas.width || world.height !== canvas.height) { world.width = canvas.width; world.height = canvas.height; }
  w.setTransform(1, 0, 0, 1, 0, 0);
  w.clearRect(0, 0, world.width, world.height);
  w.drawImage(canvas, 0, 0);
  w.translate(origin.x, origin.y);

  const draws = [], glows = [], litScreens = [];
  drawFurniture(draws, glows, Math.floor(tick / 5));
  const byDesk = new Map([...deskOf].map(([id, n]) => [n, actors.get(id)]));

  plan.desks.forEach((spot, n) => {
    const actor = byDesk.get(n);
    const agent = actor?.agent;
    const seated = actor && !actor.path.length && actor.spot?.key === spot.seat.key;
    const screen = deskScreen(agent, seated);
    const lampOn = light.lamp > 0.4 && screen !== 'off';
    const p = iso(spot.x, spot.y);
    draws.push({ depth: spot.x + spot.y + 1.5, run() {
      stamp(w, desk(n % 3), p.x, p.y);
      const frame = Math.floor((tick + n * 3) / (screen === 'waiting' ? 5 : 6)) % 4;
      w.drawImage(skewedScreen(screen, screen === 'off' ? 0 : frame).canvas, p.x + SCREEN_AT.x, p.y + SCREEN_AT.y);
      if (actor) stamp(w, deskDecor((actor.look ||= staff.look(agent.id)), lampOn), p.x, p.y);
    } });
    if (lampOn) glows.push([p.x + iso(1.8, 0.25).x, p.y + iso(1.8, 0.25).y - 12, 34, '#ffcf73', 0.34]);
    if (screen !== 'off') litScreens.push([skewedScreen(screen, Math.floor((tick + n * 3) / (screen === 'waiting' ? 5 : 6)) % 4).canvas, p.x + SCREEN_AT.x, p.y + SCREEN_AT.y]);
    if (screenGlow[screen]) glows.push([p.x + 12, p.y - 6, 22, screenGlow[screen], 0.2]);
    const front = seated && agent.state !== 'working';
    const chair = iso(spot.seat.gx, spot.seat.gy), at = spot.seat.gx + spot.seat.gy;
    draws.push({ depth: at - 0.2, run() { if (front) stamp(w, chairBack(false), chair.x, chair.y); stamp(w, chairSeat(), chair.x, chair.y); } });
    if (!front) draws.push({ depth: at + 0.2, run() { stamp(w, chairBack(true), chair.x, chair.y); } });
  });

  for (const actor of actors.values()) {
    const table = actor.spot?.table;
    if (table) draws.push({ depth: table.x + table.y + 0.9, run() { const p = iso(table.x, table.y); stamp(w, sideTable(), p.x, p.y); } });
    const pose = poseOf(actor, tick);
    const p = iso(actor.gx, actor.gy, actor.path.length ? 0 : (actor.spot?.lift || 0));
    actor.at = { x: p.x + origin.x, y: p.y + origin.y };
    draws.push({ depth: actor.gx + actor.gy + (actor.path.length ? 0 : actor.spot?.over || 0), run() {
      if (shop.on) { w.globalAlpha = 0.35; stamp(w, pose.art, p.x, p.y, pose.flip); w.globalAlpha = 1; return; }
      w.globalAlpha = 0.22;
      w.fillStyle = '#1c1430';
      w.beginPath(); w.ellipse(Math.round(p.x), Math.round(iso(actor.gx, actor.gy).y), 9, 4, 0, 0, 7); w.fill();
      w.globalAlpha = 1;
      stamp(w, pose.art, p.x, p.y, pose.flip);
      if (agentStuck(actor)) drawSmoke(p, tick + hash(actor.id) % 24, actor.spot?.kind === 'helper' ? -1 : 1);
      if (pose.pose === 'sleep') drawSleep(p, tick + hash(actor.id) % 30);
      if (pose.pose === 'coffee') { w.globalAlpha = 0.6; rect(w, '#fff', p.x + (pose.flip ? 8 : -9), p.y - 22 - (tick >> 2) % 4, 1, 2); w.globalAlpha = 1; }
    } });
  }
  draws.sort((a, b) => a.depth - b.depth).forEach((d) => d.run());

  // gece tonu yalnızca çizilen piksellere uygulanır, sonra ışıklar eklenir
  w.setTransform(1, 0, 0, 1, 0, 0);
  if (light.tint !== '#ffffff') {
    w.globalCompositeOperation = 'multiply';
    w.fillStyle = light.tint;
    w.fillRect(0, 0, world.width, world.height);
    w.globalCompositeOperation = 'destination-in';
    w.drawImage(canvas, 0, 0);
    w.translate(origin.x, origin.y);
    // ekranlar kendi ışığıyla parlar, geceden etkilenmez
    w.globalCompositeOperation = 'source-over';
    w.globalAlpha = light.lamp * 0.75;
    for (const [art, x, y] of litScreens) w.drawImage(art, x, y);
    w.globalCompositeOperation = 'lighter';
    for (const [x, y, r, color, power] of glows) {
      w.globalAlpha = Math.min(1, power * light.lamp * 1.5);
      stamp(w, softLight(color, Math.round(r * 1.3)), x, y);
    }
    w.globalCompositeOperation = 'source-over';
    for (const h of plan.hung) if (CATALOG[h.item.kind].screen) drawLit(litScreen(h), draws, light.lamp * 0.85);
    draws.forEach((d, i) => { if (d.lit) drawLit(d.lit, draws.slice(i + 1), light.lamp); });
    w.globalAlpha = 1;
    // ışık odanın dışına, boşluğa taşmasın
    w.setTransform(1, 0, 0, 1, 0, 0);
    w.globalCompositeOperation = 'destination-in';
    w.drawImage(canvas, 0, 0);
  }
  w.globalCompositeOperation = 'source-over';
  monitors = litScreens.map(([, x, y]) => ({ x: x + origin.x, y: y + origin.y + 4, w: SCREEN_W, h: SCREEN_H + 4 }));
}

/** Merkezden kenara doğru sönen, yere yatık ışık. */
const softLight = (color, r) => sprite(`light:${color}:${r}`, r * 2, r * 2, r, r, (c) => {
  const fade = c.createRadialGradient(0, 0, 0, 0, 0, r);
  [[0, 1], [0.3, 0.62], [0.6, 0.24], [0.85, 0.05], [1, 0]].forEach(([at, power]) => fade.addColorStop(at, color + Math.round(power * 255).toString(16).padStart(2, '0')));
  c.scale(1, 0.62);
  c.fillStyle = fade;
  c.fillRect(-r, -r, r * 2, r * 2);
}, { outline: false });

const litLayer = canvasOf(120, 110).getContext('2d');
/** Gecede kendi ışığıyla parlayan eşyayı ayrı katmanda çizip odaya ekler. `nearer`: önünde duranlar, ışığı örter. */
function drawLit({ left, top, paint }, nearer, power) {
  const c = litLayer, scene = w;
  c.setTransform(1, 0, 0, 1, 0, 0);
  c.clearRect(0, 0, 120, 110);
  c.translate(-left, -top);
  paint(c);
  c.globalCompositeOperation = 'destination-out';
  w = c;
  try { nearer.forEach((d) => d.run()); } finally { w = scene; }
  c.globalCompositeOperation = 'source-over';
  w.globalAlpha = power;
  w.drawImage(c.canvas, left, top);
}

/** Işıklı zemin eşyası: yere düşen ışık, aydınlanan gövde, yanan ampuller. */
function litItem(place, tick) {
  const entry = CATALOG[place.kind], p = iso(place.x, place.y), frame = tick % entry.frames;
  return { left: Math.round(p.x) - 60, top: Math.round(p.y) - 74, paint(c) {
    const art = itemSprite(place.kind, place.color, frame, place.turn);
    c.globalAlpha = 0.42;
    stamp(c, softLight('#ffc46b', 44), p.x, p.y + 6);
    c.globalAlpha = 1;
    c.globalCompositeOperation = 'destination-out';
    stamp(c, art, p.x, p.y);
    c.globalCompositeOperation = 'source-over';
    c.globalAlpha = 0.5;
    stamp(c, art, p.x, p.y);
    c.globalAlpha = 1;
    stamp(c, sprite(`lit:${place.kind}:${frame}`, art.canvas.width, art.canvas.height, art.ox, art.oy, (pen) => entry.lit(pen, frame), { outline: false }), p.x, p.y);
  } };
}

/** Duvardaki ekran. */
function litScreen({ item, wall, pos }) {
  const { flat, z } = CATALOG[item.kind], p = wall === 'L' ? iso(0, pos, z) : iso(pos, 0, z);
  return { left: Math.round(p.x) - 2, top: Math.round(p.y) - (wall === 'L' ? 34 : 2), paint: (c) => hang(c, flat(hourNow()), wall, pos, z) };
}

function drawFurniture(draws, glows, frame) {
  if (design.divider !== 'yok') {
    for (let gy = 4; gy < plan.D - 1; gy++) {
      const p = iso(plan.loungeX - 0.35, gy);
      draws.push({ depth: plan.loungeX + gy + 0.3, run() { stamp(w, dividerSprite(design.divider), p.x, p.y); } });
    }
  }
  const lifted = held?.moved ? held : null, chosen = lifted?.item || picked;
  if (chosen && shop.on && !CATALOG[chosen.kind].wall) {
    const pos = lifted?.pos || plan.placed.find((p) => p.item === chosen);
    if (pos) cellsOf(chosen, pos).forEach(([x, y]) => floorTile(w, lifted?.why ? '#ff5a4acc' : '#8dffb0cc', x + 0.04, y + 0.04, 0.92, 0.92));
  }
  if (lifted && CATALOG[lifted.item.kind].wall) {
    w.globalAlpha = lifted.why ? 0.45 : 1;
    hang(w, CATALOG[lifted.item.kind].flat(hourNow()), lifted.pos.wall, lifted.pos.pos, CATALOG[lifted.item.kind].z);
    w.globalAlpha = 1;
  }
  const shown = [...plan.placed];
  if (lifted && !lifted.pos.wall) shown.push({ item: lifted.item, kind: lifted.item.kind, color: lifted.item.color || CATALOG[lifted.item.kind].colors?.[0], turn: !!lifted.item.turn, ...lifted.pos });
  for (const place of shown) {
    const lit = CATALOG[place.kind].lit && litItem(place, frame);
    itemDraws(place, frame).forEach((part) => draws.push({ depth: part.depth, lit, run: () => part.run(w) }));
    const { glow } = CATALOG[place.kind], p = iso(place.x, place.y);
    if (glow) glows.push([p.x + (place.turn ? -glow[0] : glow[0]), p.y + glow[1], ...glow.slice(2)]);
  }
  for (const { item, wall, pos } of plan.hung) {
    const { glow, z, wall: wide } = CATALOG[item.kind];
    const p = wall === 'L' ? iso(0, pos - wide / 32, z - 10) : iso(pos + wide / 32, 0, z - 10);
    if (glow) glows.push([p.x, p.y, 34, glow, 0.4]);
  }
}

const agentStuck = (actor) => actor.agent.stuckSince && !actor.leaving && !actor.path.length;

/** Takılan ajanın başından yükselen duman; `side` ile balonun ters yanına savrulur. */
function drawSmoke(p, t, side, c = w) {
  for (let i = 0; i < 5; i++) {
    const age = (t + i * 5) % 25, size = 5 + Math.floor(age / 3), cut = size >> 2;
    const x = Math.round(p.x - size / 2 + side * (2 + age * 0.7)), y = Math.round(p.y - 26 - age * 1.1 - size / 2);
    const puff = (color, grow) => { rect(c, color, x - grow, y + cut - grow, size + 2 * grow, size - 2 * cut + 2 * grow); rect(c, color, x + cut - grow, y - grow, size - 2 * cut + 2 * grow, size + 2 * grow); };
    c.globalAlpha = 1 - age / 28;
    puff('#3a3546', 1);
    puff(i % 2 ? '#6d6780' : '#8d879c', 0);
    rect(c, '#c4bfd0', x + cut, y + 1, size >> 1, 1);
  }
  c.globalAlpha = 1;
}

function drawSleep(p, t) {
  for (let i = 0; i < 2; i++) {
    const rise = (t + i * 15) % 30;
    w.globalAlpha = 1 - rise / 30;
    const x = Math.round(p.x + 7 + rise / 5), y = Math.round(p.y - 26 - rise / 2), s = i ? 3 : 4;
    rect(w, '#fff', x, y, s, 1); rect(w, '#fff', x, y + s - 1, s, 1);
    for (let k = 1; k < s - 1; k++) rect(w, '#fff', x + s - 1 - k, y + k, 1, 1);
  }
  w.globalAlpha = 1;
}

// ---------------------------------------------------------------- kamera ve yazılar

function fit() {
  if (camera.touched || !background) return;
  const panel = shop.on ? document.getElementById('shop').offsetHeight : 0;
  const free = view.height - (54 + panel) * devicePixelRatio;
  const zoom = Math.min(view.width / background.canvas.width, free / background.canvas.height);
  camera.zoom = Math.max(0.5 * devicePixelRatio, Math.floor(zoom * 4) / 4);
  camera.x = (view.width - background.canvas.width * camera.zoom) / 2;
  camera.y = 46 * devicePixelRatio + (free - background.canvas.height * camera.zoom) / 2;
}

const toView = (at) => ({ x: at.x * camera.zoom + camera.x, y: at.y * camera.zoom + camera.y });

const toRoom = (x, y) => ({ x: (x * devicePixelRatio - camera.x) / camera.zoom - background.origin.x, y: (y * devicePixelRatio - camera.y) / camera.zoom - background.origin.y });

function drawOverlay(tick) {
  const d = devicePixelRatio, s = d * Math.min(1, Math.max(0.8, camera.zoom / (1.6 * d))); // küçük pencerede yazı da küçülür
  const standing = [...actors.values()].filter((a) => a.at && !a.leaving);
  if (!shop.on) {
    const people = standing.map((actor) => {
      const { agent } = actor, waiting = agent.state === 'waiting', stuck = !!agent.stuckSince;
      return {
        id: agent.id, ...toView(actor.at), badge: agent.badge, robot: !!agent.parentId, waiting, walking: actor.path.length > 0,
        text: stuck ? 'takıldı' : agent.state === 'idle' ? '' : (waiting ? '! ' : '') + agent.bubble, icon: stuck ? 'stuck' : agent.state === 'working' ? agent.activity : agent.state,
        right: actor.spot?.kind === 'helper', state: moodOf(agent),
      };
    });
    const screens = monitors.map((m) => ({ ...toView(m), w: m.w * camera.zoom, h: m.h * camera.zoom }));
    labels = layoutLabels(screenCtx, people, screens, camera.zoom, s, { x: 4 * d, y: 42 * d, w: view.width - 8 * d });
    for (const box of labels) {
      const { person: p } = box;
      if (box.kind === 'name') drawLabel(screenCtx, box, s, { fill: hovered === p.id ? '#4a3f63' : '#2b2236e6', ink: p.state === 'idle' ? '#cfc8dd' : '#fff', dot: STATE_COLORS[p.state] });
      else drawLabel(screenCtx, box, s, { fill: p.waiting ? '#ffb02e' : p.state === 'stuck' ? '#c8452f' : '#fffdf6', ink: p.state === 'stuck' ? '#fff' : INK, border: INK }, p.waiting && Math.floor(tick / 3) % 4 === 0 ? Math.round(3 * s) : 0);
    }
  }
  // kazanılan coin karakterin başından yükselir
  coinDrops = coinDrops.filter((drop) => tick - (drop.start ??= tick) < 16 && actors.get(drop.id)?.at);
  for (const drop of coinDrops) {
    const p = toView(actors.get(drop.id).at), age = tick - drop.start, x = Math.round(p.x + 12 * camera.zoom), y = Math.round(p.y - (14 + age) * camera.zoom), u = Math.round(1.5 * s);
    screenCtx.globalAlpha = Math.min(1, (16 - age) / 6);
    [[INK, -4, -5, 8, 10], [INK, -5, -4, 10, 8], ['#ffd257', -3, -4, 6, 8], ['#ffd257', -4, -3, 8, 6], ['#b8862c', -1, -2, 2, 4]].forEach(([color, a, b, c2, e]) => { screenCtx.fillStyle = color; screenCtx.fillRect(x + a * u, y + b * u, c2 * u, e * u); });
    screenCtx.globalAlpha = 1;
  }
}

// ---------------------------------------------------------------- bilgi kartı ve üst çubuk

const card = document.getElementById('card');
const elapsed = (since) => {
  const minutes = Math.floor((Date.now() - since) / 60000);
  if (minutes < 1) return 'az önce';
  if (minutes < 60) return `${minutes} dakikadır`;
  return minutes < 1440 ? `${Math.floor(minutes / 60)} saattir` : `${Math.floor(minutes / 1440)} gündür`;
};

const statusText = (agent) => (agent.stuckSince ? `${agent.bubble} · ${elapsed(agent.stuckSince)} ilerlemiyor` : `${agent.bubble} · ${elapsed(agent.since)}`);

function renderCard(x, y) {
  const agent = actors.get(hovered)?.agent;
  card.hidden = !agent;
  if (!agent) return;
  const line = (name, text) => { const node = card.querySelector('.' + name); node.textContent = text || ''; node.hidden = !text; };
  line('title', agent.title || agent.badge);
  line('folder', agent.parentId ? `alt ajan: ${agent.role} · ${agent.folder}` : agent.folder);
  line('state', statusText(agent));
  card.querySelector('.state').style.setProperty('--dot', STATE_COLORS[moodOf(agent)]);
  line('step', agent.step && `Adım: ${agent.step}`);
  line('detail', agent.detail);
  line('hint', (agent.openId ? 'Tıkla: sohbeti aç' : 'Terminalde açık') + (host.canClose ? ' · Sağ tık: kapat' : ''));
  const box = card.getBoundingClientRect();
  card.style.left = Math.min(x + 16, innerWidth - box.width - 8) + 'px';
  card.style.top = Math.min(y + 16, innerHeight - box.height - 8) + 'px';
}

let hudKey = '';
function renderHud() {
  const owners = agents.filter((a) => !a.parentId);
  const count = (state) => owners.filter((a) => moodOf(a) === state).length;
  const parts = [['waiting', 'seni bekliyor'], ['stuck', 'takıldı'], ['working', 'çalışıyor'], ['background', 'arka planda'], ['idle', 'boşta']];
  const shown = parts.filter(([s]) => count(s)), key = shown.map(([s]) => s + count(s)).join();
  document.getElementById('empty').hidden = agents.length > 0;
  people.refresh();
  if (key === hudKey) return;
  hudKey = key;
  document.getElementById('counts').replaceChildren(...shown.map(([state, label]) => {
    const node = document.createElement('button');
    node.title = `${count(state)} ${label}. Listelemek için tıkla.${state === 'waiting' ? ` En uzun bekleyene gitmek için ${host.jumpKey}.` : ''}`;
    node.onclick = () => people.toggleList();
    node.className = state;
    node.style.setProperty('--dot', STATE_COLORS[state]);
    const text = document.createElement('span');
    text.textContent = ' ' + label;
    node.append(String(count(state)), text);
    node.setAttribute('aria-label', `${count(state)} ${label}`);
    return node;
  }));
}

// ---------------------------------------------------------------- etkileşim

function actorAt(x, y) {
  const px = x * devicePixelRatio, py = y * devicePixelRatio;
  return [...actors.values()].filter((a) => a.at && !a.leaving).sort((a, b) => b.at.y - a.at.y).find((actor) => {
    const p = toView(actor.at), z = camera.zoom;
    return Math.abs(px - p.x) < 12 * z && py < p.y + 20 * devicePixelRatio && py > p.y - 34 * z;
  });
}

/** Fare dursa da karakterler değişir ve yürür; kart hep altındakini göstersin. */
function refreshHover() {
  if (!pointer) return;
  if (shop.on) {
    hovered = null;
    card.hidden = true;
    view.style.cursor = held || drag?.moved ? 'grabbing' : plan && background && shop.itemAt(toRoom(pointer.x, pointer.y)) ? 'grab' : 'default';
    return;
  }
  hovered = drag?.moved || people.menuOpen() ? null : actorAt(pointer.x, pointer.y)?.id || null;
  const useful = hovered ? actors.get(hovered).agent.openId : plan && background && shop.recordAt(toRoom(pointer.x, pointer.y));
  view.style.cursor = drag?.moved ? 'grabbing' : useful ? 'pointer' : 'default';
  renderCard(pointer.x, pointer.y);
}

let drag = null, pointer = null;
window.addEventListener('contextmenu', (e) => e.preventDefault());
view.addEventListener('contextmenu', (e) => {
  const actor = shop.on ? null : actorAt(e.clientX, e.clientY);
  if (actor) people.showMenu(actor.id, e.clientX, e.clientY);
});
view.addEventListener('pointercancel', () => { drag = null; if (held) shop.cancel(); });
view.addEventListener('pointerdown', (e) => { if (e.button !== 0) return; drag = { x: e.clientX, y: e.clientY, cx: camera.x, cy: camera.y, moved: false }; view.setPointerCapture(e.pointerId); if (shop.on && background) shop.press(toRoom(e.clientX, e.clientY)); });
view.addEventListener('pointermove', (e) => {
  if (!(e.buttons & 1)) { drag = null; if (held) shop.cancel(); }
  if (drag) {
    const dx = e.clientX - drag.x, dy = e.clientY - drag.y;
    if (drag.moved || Math.hypot(dx, dy) > 4) {
      drag.moved = true;
      if (held) shop.move(toRoom(e.clientX, e.clientY));
      else {
        camera.touched = true;
        camera.x = drag.cx + dx * devicePixelRatio;
        camera.y = drag.cy + dy * devicePixelRatio;
      }
    }
  }
  pointer = { x: e.clientX, y: e.clientY };
  refreshHover();
});
view.addEventListener('pointerup', (e) => {
  if (e.button !== 0) return;
  if (held) { drag = null; shop.release(); return; }
  const still = drag && !drag.moved && !shop.on, clicked = still ? actorAt(e.clientX, e.clientY) : null;
  drag = null;
  if (still && !clicked && background && shop.recordAt(toRoom(e.clientX, e.clientY))) records.toggle();
  if (clicked?.agent.openId) host.send({ type: 'open', id: clicked.agent.openId });
});
view.addEventListener('pointerleave', () => { pointer = null; hovered = null; card.hidden = true; });
view.addEventListener('dblclick', (e) => { if (!actorAt(e.clientX, e.clientY)) camera.touched = false; });
view.addEventListener('wheel', (e) => {
  e.preventDefault();
  const d = devicePixelRatio, x = e.clientX * d, y = e.clientY * d;
  const zoom = Math.max(0.5 * d, Math.min(5 * d, camera.zoom * Math.exp(-e.deltaY * 0.004)));
  camera.x = x - (x - camera.x) * (zoom / camera.zoom);
  camera.y = y - (y - camera.y) * (zoom / camera.zoom);
  camera.zoom = zoom;
  camera.touched = true;
}, { passive: false });

const soundButton = document.getElementById('sound');
function setSwitch(button, name, on) {
  button.title = `${name}: ${on ? 'açık' : 'kapalı'}`;
  button.setAttribute('aria-label', name);
  button.setAttribute('aria-pressed', on);
}
function setSound(on) {
  sound.enable(on);
  setSwitch(soundButton, 'Sesler', on);
}
soundButton.addEventListener('click', () => { setSound(!sound.on); host.send({ type: 'sound', on: sound.on }); });

/** state: on | off | denied (Mac izin vermiyor) */
let notifyState = 'off';
const notifyButton = document.getElementById('notify');
function setNotify(state) {
  if (state === 'denied' && notifyState !== 'denied') people.say('Mac bildirimlere izin vermiyor. Zile basınca ayarı açılır.');
  notifyState = state;
  setSwitch(notifyButton, 'Bildirimler', state === 'on');
}
notifyButton.addEventListener('click', () => host.send({ type: 'notify', on: notifyState !== 'on', settings: notifyState === 'denied' }));

/** news: yeni sürümdeki değişikliklerin başlıkları. Yenisi yoksa düğme görünmez. */
const updateButton = document.getElementById('update');
function setUpdate(news, busy) {
  updateButton.hidden = !news.length && !busy;
  updateButton.disabled = busy;
  updateButton.textContent = busy ? 'Güncelleniyor…' : 'Güncelle';
  updateButton.title = busy ? 'Yeni sürüm hazırlanıyor. Bitince Deskville kendini yeniden açar.' : ['Yeni sürümde:', ...news.slice(0, 8).map((title) => '• ' + title), ...(news.length > 8 ? [`ve ${news.length - 8} değişiklik daha`] : [])].join('\n');
}
updateButton.addEventListener('click', () => host.send({ type: 'update' }));
[[soundButton, 'speaker'], [notifyButton, 'bell']].forEach(([button, icon]) => button.append(iconCanvas(icon)));

// ---------------------------------------------------------------- döngü

/** Masasında yazarken görünenler; sesleri ekrandaki yerlerinden gelir. */
function typists() {
  return [...actors.values()].filter(({ agent, path, leaving, at }) => at && !path.length && !leaving && agent.state === 'working' && TYPING.has(agent.activity))
    .map(({ id, agent, at }) => ({ id, side: 2 * at.x / world.width - 1, near: at.y / world.height, robot: !!agent.parentId }));
}

let last = 0, accumulated = 0;
function frame(now) {
  requestAnimationFrame(frame);
  const dt = Math.min(0.2, (now - last) / 1000);
  // Kimse yürümüyorsa saniyede 10 kare yeter.
  const walking = [...actors.values()].some((a) => a.path.length);
  if (dt < (walking || drag ? 1 / 32 : 1 / 11)) return;
  last = now;
  accumulated += dt;
  if (!plan) return;
  for (const actor of actors.values()) if (!move(actor, dt) && actor.leaving) actors.delete(actor.id);
  const tick = Math.floor(accumulated * 10);
  const width = Math.round(innerWidth * devicePixelRatio), height = Math.round(innerHeight * devicePixelRatio);
  if (view.width !== width || view.height !== height) { view.width = width; view.height = height; }
  drawWorld(tick);
  fit();
  screenCtx.clearRect(0, 0, width, height);
  screenCtx.imageSmoothingEnabled = false;
  screenCtx.drawImage(world, Math.round(camera.x), Math.round(camera.y), world.width * camera.zoom, world.height * camera.zoom);
  drawOverlay(tick);
  if (pointer && !drag) refreshHover();
  shop.follow();
  const light = daylight(hourNow());
  document.body.style.background = blend('#a8c6c4', '#1d1f38', light.lamp);
  if (sound.on) sound.typing(typists());
}

// Veri değişmese de zaman geçer: kahvesi biten koltuğa geçsin.
setInterval(() => { if (agents.length) update(agents); }, 20000);

/** Uygulama açılınca kayıtlı düzeni ve kazanılmış coin'i verir. */
function restore(text, earned) {
  design = readDesign(text);
  earnedCoins = earned;
  // Kayıt okunmadan kadroya kimse alınmaz; yoksa boş ofis kayıtlı ofisin üstüne yazılır.
  restored = true;
  staff.hire(agents);
  for (const actor of actors.values()) actor.look = null;
  redesign();
  shop.render();
}

function earn(winners, earned) {
  earnedCoins = earned;
  coinDrops.push(...winners.map((id) => ({ id })));
  sound.play('coin');
  shop.render();
}

window.office = { figure: crew.figure, bubble: crew.bubble, update, setSound, setNotify, setUpdate, sound, restore, earn, closed: people.closed, say: people.say, records: records.update, state: () => ({ actors, plan, camera, labels, design }) };
renderHud();
shop.render();
requestAnimationFrame(frame);
host.send({ type: 'ready' });
