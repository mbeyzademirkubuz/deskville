// Düzenleme modu: eşyayı sürükleyerek taşıma, mağaza, depo ve renkler.
const shop = { on: false };
let held = null, picked = null; // sürüklenen ve seçili eşya

(() => {
  const node = (id) => document.getElementById(id);
  const make = (tag, className, text) => { const n = document.createElement(tag); if (className) n.className = className; if (text !== undefined) n.textContent = text; return n; };
  const coinText = (n) => n.toLocaleString('tr-TR');
  const GROUPS = {
    rest: { title: 'Dinlenme', kinds: ['sofa', 'bean', 'counter', 'cooler'] },
    green: { title: 'Bitki', kinds: ['plant', 'cactus', 'palm', 'tree'] },
    fun: { title: 'Eşya', kinds: ['lamp', 'books', 'aquarium', 'tv', 'arcade', 'pong', 'piano', 'cat', 'trophy'] },
    hang: { title: 'Duvara', kinds: ['board', 'shelf', 'poster', 'catposter', 'clock', 'dart', 'painting', 'neon'] },
  };
  let tab = 'rest', noteTimer = 0;
  const fresh = new Set(); // bu düzenlemede alınanlar geri verilebilir

  const save = () => host.send({ type: 'save', design: JSON.stringify(design) });

  function say(text) {
    node('note').textContent = text;
    clearTimeout(noteTimer);
    noteTimer = setTimeout(() => { node('note').textContent = ''; }, 5000);
  }

  // ------------------------------------------------------------- panel

  function thumbnail(draw) {
    const canvas = canvasOf(120, 88), c = canvas.getContext('2d');
    c.imageSmoothingEnabled = false;
    draw(c, canvas);
    return canvas;
  }
  const centred = (c, art, canvas) => {
    const k = Math.min(2, canvas.width / art.width, canvas.height / art.height);
    c.drawImage(art, (canvas.width - art.width * k) / 2, (canvas.height - art.height * k) / 2, art.width * k, art.height * k);
  };
  function itemThumb(kind) {
    const entry = CATALOG[kind];
    if (entry.wall) return thumbnail((c, canvas) => centred(c, entry.flat(10.2), canvas));
    const [w, d] = entry.size, art = canvasOf((w + d) * 16 + 8, entry.tall + (w + d) * 8 + 6), a = art.getContext('2d');
    a.translate(d * 16 + 4, entry.tall + 2);
    itemDraws({ kind, color: entry.colors?.[0], turn: false, x: 0, y: 0 }, 0).forEach((part) => part.run(a));
    return thumbnail((c, canvas) => centred(c, art, canvas));
  }
  function styleThumb(group, option) {
    return thumbnail((c, { width: w, height: h }) => {
      if (group === 'wall') { c.scale(2, 2); option.paint(c, w / 2, WALL); }
      else if (group === 'floor') { c.scale(1.5, 1.5); c.translate(40, -10); for (let x = 0; x < 5; x++) for (let y = 0; y < 5; y++) floorTile(c, option.checks ? option.checks[(x + y) % 2] : option.planks[hash(`f${x >> 1},${y}`) % 4], x, y); }
      else if (group === 'rug') option.colors?.forEach((color, i) => { c.save(); c.translate(w / 2, 8); floorTile(c, color, i * 0.4, i * 0.4, 4.4 - i * 0.8, 4.4 - i * 0.8); c.restore(); });
      else if (option.price || option.wood) { const art = dividerSprite(Object.keys(STYLES.divider.options).find((k) => STYLES.divider.options[k] === option)); centred(c, art.canvas, { width: w, height: h }); }
    });
  }

  function tile(key, art, name, status, { poor, chosen } = {}) {
    const button = make('button', 'tile');
    button.dataset.key = key;
    if (chosen) button.setAttribute('aria-pressed', 'true');
    button.classList.toggle('poor', !!poor);
    button.append(art, make('span', 'name', name), make('span', 'status', status));
    return button;
  }

  function renderShelf() {
    const focus = document.activeElement?.dataset?.key;
    const tiles = GROUPS[tab]
      ? GROUPS[tab].kinds.map((kind) => {
        const stored = inDepot(plan, kind).length, { name, price } = CATALOG[kind];
        const button = tile(kind, itemThumb(kind), name, stored ? `Depoda ${stored}` : `● ${coinText(price)}`, { poor: !stored && balance() < price });
        button.onclick = () => bring(kind);
        return button;
      })
      : Object.entries(STYLES[tab].options).map(([key, option]) => {
        const owned = ownsStyle(tab, key), chosen = design[tab] === key;
        const button = tile(key, styleThumb(tab, option), option.name, chosen ? 'Kullanılıyor' : owned ? 'Senin' : `● ${coinText(option.price)}`, { poor: !owned && balance() < option.price, chosen });
        button.onclick = () => style(tab, key);
        return button;
      });
    node('shelf').replaceChildren(...tiles);
    node('tabs').replaceChildren(...[...Object.entries(GROUPS), ...Object.entries(STYLES)].map(([key, { title }]) => {
      const button = make('button', '', title);
      button.setAttribute('aria-pressed', key === tab);
      button.dataset.key = 'tab-' + key;
      button.onclick = () => { tab = key; node('shelf').scrollLeft = 0; renderShelf(); };
      return button;
    }));
    if (focus) document.querySelector(`#shop [data-key="${focus}"]`)?.focus({ preventScroll: true });
  }

  function renderPicked() {
    const box = node('picked');
    box.replaceChildren();
    if (!shop.on || !picked) return;
    const entry = CATALOG[picked.kind], colors = make('div', 'line'), buttons = make('div', 'line');
    box.setAttribute('aria-label', entry.name);
    box.append(buttons, colors);
    entry.colors?.forEach((color, i) => {
      const swatch = make('button', 'swatch');
      swatch.style.background = color;
      swatch.setAttribute('aria-label', `Renk ${i + 1}`);
      swatch.setAttribute('aria-pressed', (picked.color || entry.colors[0]) === color);
      swatch.onclick = () => { picked.color = color; commit(); };
      colors.append(swatch);
    });
    const action = (text, run) => { const button = make('button', '', text); button.onclick = run; buttons.append(button); };
    if (entry.turns) action('Çevir', turn);
    action('Depoya kaldır', store);
    if (fresh.has(picked.id)) action(`Geri ver (● ${coinText(entry.price)})`, giveBack);
  }

  /** Düğmeler seçili eşyanın üstünde durur; yer yoksa altına geçer. Sürüklerken gizlenir. */
  shop.follow = () => {
    const box = node('picked'), at = shop.on && picked && !held?.moved && [...plan.placed, ...plan.hung].find((p) => p.item === picked);
    box.hidden = !at;
    if (!at) return;
    const area = bounds(at), d = devicePixelRatio, a = toView({ x: area.x + background.origin.x, y: area.y + background.origin.y });
    const left = a.x / d, top = a.y / d, width = area.w * camera.zoom / d, height = area.h * camera.zoom / d;
    const floor = innerHeight - node('shop').offsetHeight - 20, above = top - box.offsetHeight - 10;
    const y = above > 46 ? above : Math.min(top + height + 10, floor - box.offsetHeight);
    box.style.left = Math.round(Math.max(10, Math.min(left + width / 2 - box.offsetWidth / 2, innerWidth - box.offsetWidth - 10))) + 'px';
    box.style.top = Math.round(Math.max(46, y)) + 'px';
  };

  /** Eşyanın ekranda kapladığı dikdörtgen, odanın koordinatlarıyla. */
  function bounds(at) {
    const entry = CATALOG[at.item.kind];
    if (entry.wall) { const p = at.wall === 'L' ? iso(0, at.pos, entry.z) : iso(at.pos, 0, entry.z), slope = entry.wall / 2; return { x: p.x, y: p.y - (at.wall === 'L' ? slope : 0), w: entry.wall, h: entry.flat(0).height + slope }; }
    const p = iso(at.x, at.y), [w, d] = sizeOf(at.item);
    return { x: p.x - d * 16, y: p.y - entry.tall, w: (w + d) * 16, h: entry.tall + (w + d) * 8 };
  }

  function render() {
    node('coins').querySelector('span').textContent = coinText(balance());
    node('edit').textContent = shop.on ? 'Bitti' : 'Düzenle';
    node('edit').setAttribute('aria-pressed', shop.on);
    node('shop').hidden = !shop.on;
    renderPicked();
    if (!shop.on || !plan) return;
    renderShelf();
  }
  shop.render = render;

  // ------------------------------------------------------------- değişiklikler

  function commit() { save(); redesign(); render(); }

  function bring(kind) {
    const result = bringItem(plan, kind);
    if (result.error) return say(result.error);
    if (result.bought) { fresh.add(result.item.id); sound.play('coin'); }
    picked = result.item;
    say(result.bought ? 'Senin oldu, sürükleyip yerini seç' : 'Depodan çıktı, sürükleyip yerini seç');
    commit();
  }

  function style(group, key) {
    const wasMine = ownsStyle(group, key), result = chooseStyle(group, key);
    if (result.error) return say(result.error);
    if (!wasMine) sound.play('coin');
    commit();
  }

  function turn() {
    if (!picked || !CATALOG[picked.kind].turns) return;
    furnish(plan, picked.id);
    const turned = { ...picked, turn: !picked.turn }, pos = positionOf(plan, picked), why = pos && whyNot(plan, turned, pos);
    if (why) { redesign(); return say(`Burada dönmüyor: ${why.toLocaleLowerCase('tr-TR')}`); }
    picked.turn = turned.turn;
    if (pos) picked.at = toAt(plan, pos);
    commit();
  }

  function store() {
    if (!picked) return;
    picked.away = true;
    say(`${CATALOG[picked.kind].name} depoya kalktı`);
    picked = null;
    commit();
  }

  function giveBack() {
    fresh.delete(picked.id);
    returnItem(picked);
    say('Coin geri geldi');
    picked = null;
    commit();
  }

  shop.toggle = (on = !shop.on) => {
    if (!plan) return;
    if (on) { people.toggleList(false); records.toggle(false); }
    if (held) shop.cancel();
    shop.on = on;
    picked = null;
    fresh.clear();
    node('note').textContent = on ? 'Eşyaları sürükleyerek taşı' : '';
    camera.touched = false;
    render();
  };

  // ------------------------------------------------------------- sürükleme

  const alpha = new WeakMap();
  function solid(canvas, x, y) {
    x = Math.floor(x); y = Math.floor(y);
    if (x < 0 || y < 0 || x >= canvas.width || y >= canvas.height) return false;
    if (!alpha.has(canvas)) alpha.set(canvas, canvas.getContext('2d').getImageData(0, 0, canvas.width, canvas.height).data);
    return alpha.get(canvas)[(y * canvas.width + x) * 4 + 3] > 0;
  }

  /** Bu noktada görünen eşya; odanın koordinatlarıyla. */
  shop.itemAt = ({ x, y }) => {
    const near = [...plan.placed].sort((a, b) => b.x + b.y - a.x - a.y);
    for (const place of near) {
      const entry = CATALOG[place.kind];
      for (const [i, part] of (entry.parts || [{ dx: 0 }]).entries()) {
        const art = itemSprite(place.kind, place.color, 0, place.turn, entry.parts ? i : undefined);
        const at = place.turn ? iso(place.x, place.y + part.dx) : iso(place.x + part.dx, place.y);
        if (solid(art.canvas, (place.turn ? at.x - x : x - at.x) + art.ox, y - at.y + art.oy)) return place.item;
      }
    }
    return hungAt({ x, y }, plan.hung);
  };

  /** Duvardaki pano ya da raf; düzenleme dışında da tıklanır. */
  shop.recordAt = (point) => hungAt(point, plan.hung.filter(({ item }) => CATALOG[item.kind].opensRecords));

  function hungAt({ x, y }, among) {
    return among.find(({ item, wall, pos }) => {
      const art = CATALOG[item.kind].flat(0), at = wall === 'L' ? iso(0, pos, CATALOG[item.kind].z) : iso(pos, 0, CATALOG[item.kind].z);
      const u = Math.floor(x - at.x), v = y - at.y - (wall === 'L' ? -1 : 1) * (u >> 1);
      return u >= 0 && u < art.width && v >= 0 && v < art.height;
    })?.item || null;
  }

  const floorPoint = ({ x, y }) => ({ gx: x / 32 + y / 16, gy: y / 16 - x / 32 });

  shop.press = (point) => {
    const item = shop.itemAt(point);
    if (!item) { if (picked) { picked = null; renderPicked(); } return false; }
    const pos = positionOf(plan, item);
    const grab = pos.wall ? point.x - (pos.wall === 'L' ? -pos.pos : pos.pos) * 16 : { gx: floorPoint(point).gx - pos.x, gy: floorPoint(point).gy - pos.y };
    held = { item, grab, pos, why: null, moved: false, id: item.id };
    picked = item;
    renderPicked();
    return true;
  };

  shop.move = (point) => {
    if (!held.moved) { held.moved = true; redesign(); }
    const { item, grab } = held, clamp = (v, low, high) => Math.max(low, Math.min(high, v));
    if (CATALOG[item.kind].wall) {
      const wide = CATALOG[item.kind].wall / 16, left = (point.x - grab) / 16, snap = (v) => Math.round(v * 4) / 4;
      held.pos = left + wide / 2 < 0
        ? { wall: 'L', pos: clamp(snap(-left), Math.ceil(wide * 4 + 0.5) / 4, plan.D - 2.5) }
        : { wall: 'R', pos: clamp(snap(left), 0.25, Math.floor((plan.W - 0.1 - wide) * 4) / 4) };
    } else {
      const at = floorPoint(point), [w, d] = sizeOf(item);
      held.pos = { x: clamp(Math.round(at.gx - grab.gx), 0, plan.W - w), y: clamp(Math.round(at.gy - grab.gy), 0, plan.D - d) };
    }
    held.why = whyNot(plan, item, held.pos);
  };

  shop.release = () => {
    const { item, pos, moved } = held, why = moved && whyNot(plan, item, pos);
    held = null;
    if (!moved) return;
    if (why) { say(why); redesign(); return; }
    item.at = toAt(plan, pos);
    commit();
  };

  shop.cancel = () => { const { moved } = held; held = null; if (moved) redesign(); };

  // ------------------------------------------------------------- düğmeler ve klavye

  node('edit').addEventListener('click', () => shop.toggle());
  node('coins').addEventListener('click', () => shop.toggle(true));
  node('shelf').addEventListener('wheel', (e) => { if (!e.deltaX) node('shelf').scrollLeft += e.deltaY; }, { passive: true });
  window.addEventListener('keydown', (e) => {
    if (!shop.on || e.metaKey || e.ctrlKey || e.altKey) return;
    if (e.key === 'Escape') { if (held) shop.cancel(); else shop.toggle(false); }
    else if (held) return;
    else if (e.key === 'r' || e.key === 'R') turn();
    else if (e.key === 'Backspace' || e.key === 'Delete') store();
    else return;
    e.preventDefault();
  });
})();
