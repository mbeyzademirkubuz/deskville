// Boştakilerin vakti: oyunlara sırayla girerler, yer bulamayan kahve içer ya da koltukta oyalanır.
const games = (() => {
  const ROUND = 3 * 60000; // bir oyunun süresi, sonra yer başkasına geçer
  const HIT = 6, POINT_END = 14; // topun karşıya geçişi ve sayı sevinci; tick, saniyede 10
  const THROW = 12, AIM = 7, FLIGHT = 3, SET_END = 16;
  const rounds = new Map(); // oyun → { started, ends }
  const shows = new Map(); // masa tenisi ve dartta o an olan biten
  const chance = (...parts) => hash(parts.join());

  // ---------------------------------------------------------------- kim ne yapacak

  /** Dinlenmiş olanları oyunlara, kalanları koltuk ve kahveye dağıtır. `take(agent, spot)` yeri verir. */
  function assign(idle, taken, take) {
    const now = Date.now(), spotOf = (agent) => actors.get(agent.id)?.spot;
    const rested = (agent) => now - agent.since >= COFFEE_MINUTES * 60000;
    const queue = new Set(idle.filter(rested)), last = (agent) => actors.get(agent.id)?.played || { at: 0 };
    const ended = (game) => now >= (rounds.get(game.id)?.ends || 0), playersOf = (game) => [...queue].filter((agent) => game.spots.some((spot) => spot.key === spotOf(agent)?.key));
    // Bekleyen kimse yoksa oyunlar birlikte biter ki oynayanlar yer değiştirsin.
    const swap = queue.size <= plan.games.reduce((sum, game) => sum + game.spots.length, 0) && plan.games.some((game) => ended(game) && playersOf(game).length);
    const tables = plan.games.map((game) => {
      const mates = playersOf(game), over = swap || ended(game);
      if (over) for (const agent of mates) actors.get(agent.id).played = { at: now, id: game.id };
      return { ...game, mates: over ? [] : mates, started: rounds.get(game.id)?.started || 0 };
    });
    for (const { mates } of tables) mates.forEach((agent) => queue.delete(agent));
    // Yarım kalan oyun önce tamamlanır, sonra en uzun süredir oynanmayan açılır.
    tables.sort((a, b) => b.mates.length - a.mates.length || a.started - b.started);
    for (const { id, needs, spots, mates } of tables) {
      const next = [...queue].sort((a, b) => last(a).at - last(b).at || (last(a).id === id) - (last(b).id === id) || hash(a.id) - hash(b.id)).slice(0, spots.length - mates.length);
      if (mates.length + next.length < needs) { mates.forEach((agent) => queue.add(agent)); continue; }
      if (!mates.length) rounds.set(id, { started: now, ends: now + ROUND + chance(id, now) % 60000 });
      for (const agent of mates) take(agent, spots.find((spot) => spot.key === spotOf(agent).key));
      for (const agent of next) { take(agent, spots.find((spot) => !taken.has(spot.key))); queue.delete(agent); }
    }
    rest(idle.filter((agent) => queue.has(agent) || !rested(agent)), rested, taken, take);
  }

  /** İşi yeni biten kahveye, ötekiler koltuğa. Yeri uygun olan kalkmaz. */
  function rest(people, rested, taken, take) {
    const coffee = plan.breaks.filter((spot) => spot.kind === 'coffee'), current = (agent, spots) => spots.find((spot) => spot.key === actors.get(agent.id)?.spot?.key && !taken.has(spot.key));
    const wish = (agent) => (rested(agent) ? [plan.seats, coffee] : [coffee, plan.seats]), waiting = [];
    for (const agent of people) {
      const same = current(agent, wish(agent)[0]);
      if (same) take(agent, same); else waiting.push(agent);
    }
    for (const agent of waiting) {
      const [first, second] = wish(agent), free = (spots) => spots.find((spot) => !taken.has(spot.key));
      const spot = free(first) || current(agent, second) || free(second);
      if (spot) take(agent, spot);
    }
  }

  // ---------------------------------------------------------------- oyunun akışı

  /** Her karede bir kez: yerini alanlar oynamaya başlar, sayılar ve atışlar ilerler. */
  function step(tick) {
    const ready = new Map([...actors.values()].filter((a) => !a.path.length && !a.leaving && a.spot?.game && a.agent.state === 'idle').map((a) => [a.spot.key, a]));
    for (const { id, kind, needs, spots } of plan.games) {
      const players = spots.map((spot) => ready.get(spot.key)), here = players.filter(Boolean).length;
      if (kind === 'play' || !here || here < needs) { shows.delete(id); continue; }
      let show = shows.get(id);
      if (kind === 'dart') { throwing(id, spots, players, show, tick); continue; }
      if (!show) shows.set(id, show = { at: tick, turn: 0, side: chance(id, tick) % 2 });
      show.players = players;
      show.hits = 3 + chance(id, show.turn) % 7;
      // Sayıyı alan servis atar.
      while (tick - show.at >= show.hits * HIT + POINT_END) { show.side = winner(show); show.at += show.hits * HIT + POINT_END; show.turn++; show.hits = 3 + chance(id, show.turn) % 7; }
    }
    for (const id of shows.keys()) if (!plan.games.some((game) => game.id === id)) shows.delete(id);
  }

  /** Dart: çizgideki üç ok atar, sonra bekleyenle yer değiştirir. */
  function throwing(id, spots, [thrower, waiter], show, tick) {
    const other = waiter || [...actors.values()].find((a) => a.spot?.key === spots[1]?.key), done = show && tick - show.at >= 3 * THROW + SET_END;
    if (waiter && (done || ![...actors.values()].some((a) => a.spot?.key === spots[0].key))) {
      shows.delete(id);
      for (const [actor, spot] of [[thrower, spots[1]], [waiter, spots[0]]]) if (actor) Object.assign(actor, { spot, path: [{ gx: spot.gx, gy: spot.gy }] });
    } else if (!thrower) shows.delete(id);
    else if (!show || done) shows.set(id, { at: tick, turn: chance(id, tick), side: other && other.id < thrower.id ? 1 : 0, thrower });
    else show.thrower = thrower;
  }

  /** Son vuran sayıyı alır. */
  const winner = ({ side, hits }) => (side + hits - 1) % 2;
  const active = (id) => shows.has(id);

  /** Boştaki birinin duruşu: [poz, kare]. */
  function pose(actor, tick) {
    const { spot } = actor, t = tick + hash(actor.id) % 40, show = shows.get(spot?.game), blink = t % 20 === 0 ? 1 : 0;
    if (spot?.kind === 'coffee') return ['coffee', t % 40 < 8 ? 1 : 0];
    if (spot?.kind === 'play') return ['play', Math.floor(t / 3) % 2];
    if (spot?.kind === 'pong') {
      if (!show) return ['pong', 0];
      const me = show.players.indexOf(actor), age = tick - show.at, over = age - show.hits * HIT;
      if (over >= 2) return winner(show) === me ? ['cheer', Math.floor(age / 2) % 2] : ['stand', over < 8 ? 1 : 0];
      const beat = Math.round(age / HIT), off = age - beat * HIT;
      if (beat > show.hits || (show.side + beat) % 2 !== me || Math.abs(off) > 1) return ['pong', 0];
      return ['pong', off < 0 ? 1 : 2];
    }
    if (spot?.kind === 'dart') {
      if (show?.thrower !== actor) return ['stand', blink];
      const age = tick - show.at, n = Math.floor(age / THROW);
      if (n >= 3) return chance(spot.game, show.turn) % 3 ? ['stand', blink] : ['cheer', Math.floor(age / 2) % 2];
      return age % THROW < AIM ? ['dart', 0] : age % THROW < AIM + 3 ? ['dart', 1] : ['stand', 0];
    }
    return reads(actor) ? ['read', t % 50 < 3 ? 1 : 0] : ['console', Math.floor(t / 2) % 2];
  }

  /** Koltukta kitap mı, el konsolu mu; arada değişir. */
  const reads = (actor) => (hash(actor.id) + Math.floor(Date.now() / 600000)) % 2 === 0;

  const DOING = { pong: 'masa tenisi oynuyor', dart: 'dart atıyor', coffee: 'kahve içiyor', arcade: 'atari oynuyor', piano: 'piyano çalıyor' };
  /** Bilgi kartı için: boştaki biri ne yapıyor? */
  function doing(actor) {
    if (actor.path.length) return '';
    return DOING[actor.spot?.of] || DOING[actor.spot?.kind] || (reads(actor) ? 'kitap okuyor' : 'el konsolu oynuyor');
  }

  // ---------------------------------------------------------------- top ve dartlar

  function draw(draws, tick) {
    for (const { id, kind } of plan.games) {
      const show = shows.get(id);
      if (!show) continue;
      if (kind === 'pong') drawBall(draws, plan.placed.find((place) => place.item.id === id), show, tick - show.at);
      else drawDarts(draws, plan.hung.find(({ item }) => item.id === id), show, tick - show.at);
    }
  }

  function drawBall(draws, place, show, age) {
    const n = Math.min(Math.floor(age / HIT), show.hits - 1), u = (age - n * HIT) / HIT, from = (show.side + n) % 2;
    if (!place || u > 1.7) return; // sayı oldu, top yerde
    const lane = (k) => 0.6 + (chance(place.item.id, show.turn, k) % 9) / 10;
    const along = from ? 3.1 - u * 3.2 : -0.1 + u * 3.2, across = lane(n) + (lane(n + 1) - lane(n)) * u;
    // Fileyi aşar, karşı yarıda bir kez seker; kaçan top yere düşer.
    const high = u < 0.7 ? 18 - 5 * (u / 0.7) + 14 * (u / 0.7) * (1 - u / 0.7) : u <= 1 ? 13 + 16 * (u - 0.7) : Math.max(1, 18 - 30 * (u - 1) ** 2 - 12 * (u - 1));
    const gx = place.x + (place.turn ? across : along), gy = place.y + (place.turn ? along : across);
    draws.push({ depth: gx + gy + 0.7, run() {
      const p = iso(gx, gy, high), shadow = iso(gx, gy, u <= 1 ? 12 : 0);
      w.globalAlpha = 0.3; rect(w, '#10291f', Math.round(shadow.x), Math.round(shadow.y), 2, 1); w.globalAlpha = 1;
      rect(w, '#ffb545', Math.round(p.x), Math.round(p.y) - 1, 2, 2); rect(w, '#fff0c9', Math.round(p.x), Math.round(p.y) - 1, 1, 1);
    } });
  }

  const FLIGHTS = ['#5ac8ff', '#ffd257'];
  function drawDarts(draws, board, show, age) {
    if (!board) return;
    const left = board.wall === 'L', corner = left ? iso(0, board.pos, CATALOG.dart.z) : iso(board.pos, 0, CATALOG.dart.z);
    const hole = (n) => {
      const x = 4 + chance(board.item.id, show.turn, n, 'x') % 11, y = 4 + chance(board.item.id, show.turn, n, 'y') % 11;
      return { x: corner.x + x, y: corner.y + y + (left ? -1 : 1) * (x >> 1) };
    };
    const dart = (x, y) => { rect(w, '#f4f4fa', Math.round(x), Math.round(y), 2, 1); rect(w, FLIGHTS[show.side], Math.round(x) + (left ? 2 : -2), Math.round(y) - 1, 2, 3); };
    const landed = Array.from({ length: 3 }, (_, n) => n).filter((n) => age >= n * THROW + AIM + FLIGHT);
    // Duvara saplananlar herkesin arkasında kalır.
    if (landed.length) draws.push({ depth: -1, run() { landed.forEach((n) => { const at = hole(n); dart(at.x, at.y); }); } });
    const n = Math.floor(age / THROW), u = (age - n * THROW - AIM) / FLIGHT, { thrower } = show;
    if (n > 2 || u < 0 || u >= 1) return;
    const hand = iso(thrower.gx, thrower.gy, 22), start = { x: hand.x + (left ? -10 : 10), y: hand.y }, end = hole(n);
    draws.push({ depth: (thrower.gx + thrower.gy) * (1 - u), run: () => dart(start.x + (end.x - start.x) * u, start.y + (end.y - start.y) * u - 6 * u * (1 - u)) });
  }

  return { assign, step, active, pose, doing, draw };
})();
