// Bütün pikseller kodla çizilir; dışarıdan görsel dosyası yok.
// İzometrik düzen: gx sağ-aşağı, gy sol-aşağı, z yukarı (piksel).
const iso = (gx, gy, z = 0) => ({ x: (gx - gy) * 16, y: (gx + gy) * 8 - z });

const INK = '#2b2236';

function canvasOf(w, h) {
  const canvas = document.createElement('canvas');
  canvas.width = w;
  canvas.height = h;
  return canvas;
}

function shade(hex, factor) {
  const n = parseInt(hex.slice(1), 16);
  const mix = (v) => Math.max(0, Math.min(255, Math.round(factor > 1 ? v + (255 - v) * (factor - 1) : v * factor)));
  return `rgb(${mix(n >> 16)},${mix((n >> 8) & 255)},${mix(n & 255)})`;
}

function hash(text) {
  let h = 2166136261;
  for (const ch of text) h = Math.imul(h ^ ch.codePointAt(0), 16777619);
  return (h ^ (h >>> 13)) >>> 0;
}

const rect = (c, color, x, y, w, h) => { c.fillStyle = color; c.fillRect(Math.round(x), Math.round(y), w, h); };

/** Dışbükey çokgeni kenar yumuşatması olmadan boyar. */
function poly(c, color, points) {
  c.fillStyle = color;
  const ys = points.map((p) => p.y);
  for (let y = Math.floor(Math.min(...ys)); y < Math.ceil(Math.max(...ys)); y++) {
    let left = Infinity, right = -Infinity;
    points.forEach((a, i) => {
      const b = points[(i + 1) % points.length];
      if (a.y === b.y) return;
      const t = (y + 0.5 - a.y) / (b.y - a.y);
      if (t < 0 || t > 1) return;
      const x = a.x + (b.x - a.x) * t;
      left = Math.min(left, x);
      right = Math.max(right, x);
    });
    if (right > left) c.fillRect(Math.round(left), y, Math.max(1, Math.round(right) - Math.round(left)), 1);
  }
}

// Çevrilen eşya ayna görüntüsüyle çizilir; ışık yönü bozulmasın diye yan yüz tonları da yer değiştirir.
let mirrorTones = false;

/** Kutu: üst, sol (+gy) ve sağ (+gx) yüzleri görünür. */
function box(c, color, gx, gy, z, w, d, h, tones = [1.12, 0.86, 0.68]) {
  const p = (x, y, up) => iso(x, y, up);
  if (mirrorTones) tones = [tones[0], tones[2], tones[1]];
  poly(c, shade(color, tones[1]), [p(gx, gy + d, z), p(gx + w, gy + d, z), p(gx + w, gy + d, z + h), p(gx, gy + d, z + h)]);
  poly(c, shade(color, tones[2]), [p(gx + w, gy, z), p(gx + w, gy + d, z), p(gx + w, gy + d, z + h), p(gx + w, gy, z + h)]);
  poly(c, shade(color, tones[0]), [p(gx, gy, z + h), p(gx + w, gy, z + h), p(gx + w, gy + d, z + h), p(gx, gy + d, z + h)]);
}

const floorTile = (c, color, gx, gy, w = 1, d = 1) =>
  poly(c, color, [iso(gx, gy), iso(gx + w, gy), iso(gx + w, gy + d), iso(gx, gy + d)]);

/** Düz çizimi, sağ-aşağı inen (+1) ya da sağ-yukarı çıkan (-1) duvara yatırır. */
function skew(c, flat, x, y, slope) {
  for (let u = 0; u < flat.width; u++) {
    c.drawImage(flat, u, 0, 1, flat.height, x + u, y + slope * (u >> 1), 1, flat.height);
  }
}

function flat(w, h, draw) {
  const canvas = canvasOf(w, h);
  draw(canvas.getContext('2d'));
  return canvas;
}

/** Dolu piksellerin çevresine koyu kontur ekler. */
function outlined(canvas, color = INK) {
  const c = canvas.getContext('2d');
  const { width: w, height: h } = canvas;
  const src = c.getImageData(0, 0, w, h).data;
  const solid = (x, y) => x >= 0 && y >= 0 && x < w && y < h && src[(y * w + x) * 4 + 3] > 0;
  c.fillStyle = color;
  for (let y = 0; y < h; y++) {
    for (let x = 0; x < w; x++) {
      if (!solid(x, y) && (solid(x - 1, y) || solid(x + 1, y) || solid(x, y - 1) || solid(x, y + 1))) c.fillRect(x, y, 1, 1);
    }
  }
  return canvas;
}

const cache = new Map();
/** Çizimi bir kez yapıp saklar. (ox, oy) sprite içindeki zemin noktasıdır. */
function sprite(key, w, h, ox, oy, draw, { outline = true } = {}) {
  let made = cache.get(key);
  if (!made) {
    if (cache.size > 1500) cache.clear();
    const canvas = canvasOf(w, h);
    const c = canvas.getContext('2d');
    c.translate(ox, oy);
    draw(c);
    c.setTransform(1, 0, 0, 1, 0, 0);
    if (outline) outlined(canvas);
    made = { canvas, ox, oy };
    cache.set(key, made);
  }
  return made;
}

function stamp(c, made, x, y, flip = false) {
  if (!flip) return c.drawImage(made.canvas, Math.round(x) - made.ox, Math.round(y) - made.oy);
  c.save();
  c.translate(Math.round(x), 0);
  c.scale(-1, 1);
  c.drawImage(made.canvas, -made.ox, Math.round(y) - made.oy);
  c.restore();
}

// ---------------------------------------------------------------- insanlar

const SKIN = ['#ffd9b8', '#f2bd94', '#d99a6c', '#a86b45', '#7a4a30'];
const HAIR = ['#3a2a2a', '#6b3f2a', '#a8622f', '#e0b04c', '#c8452f', '#4a4a5c', '#d9d3cf', '#7a4b9a'];
const SHIRT = ['#e4573d', '#f09a36', '#f2cc4d', '#5fb35a', '#2fa08c', '#3f8fd2', '#5a63c8', '#9a5cc0', '#e27aa6', '#f1ece2'];
const PANTS = ['#34405e', '#4b3a4f', '#5b5148', '#2f4f4f'];
const HIS_STYLES = ['short', 'curly', 'cap', 'side'];
const HER_STYLES = ['long', 'pony', 'braid', 'bob', 'bun', 'curls', 'scarf'];

/** Görünüş kimlikten türer, kadın mı erkek mi olduğuna kadro (staff.js) karar verir. Her özellik ayrı karılır ki karakterler birbirine benzemesin. */
function lookOf(id, woman = hash('woman' + id) % 2 === 0) {
  const roll = (trait, sides) => hash(trait + id + trait) % sides;
  const pick = (trait, list) => list[roll(trait, list.length)];
  const shirt = pick('shirt', SHIRT);
  return {
    key: hash(id).toString(36) + woman, woman,
    skin: pick('skin', SKIN), hair: pick('hair', HAIR), shirt, pants: pick('pants', PANTS),
    style: pick('style', woman ? HER_STYLES : HIS_STYLES), outfit: woman ? pick('outfit', ['dress', 'skirt', 'pants']) : 'pants',
    accent: pick('accent', SHIRT.filter((color) => color !== shirt)), cap: pick('cap', SHIRT), glasses: roll('glasses', 4) === 0,
    headphones: roll('phones', 4) === 0, beard: !woman && roll('beard', 5) === 0, mug: pick('mug', SHIRT), decor: roll('decor', 4),
  };
}

/** Kadınların saçı ya da başörtüsü; `hair` örtülüde örtünün rengidir. Arkadan bakınca saçın üstünde kalan tutam koyu çizilir ki seçilsin. */
function locks(c, { style, accent, skin }, hair, top, back) {
  const deep = shade(hair, 0.78);
  if (style === 'long') {
    rect(c, hair, 4, top + 4, 2, 10);
    if (back) { rect(c, hair, -5, top + 7, 10, 7); rect(c, deep, -2, top + 8, 1, 6); rect(c, deep, 2, top + 8, 1, 6); }
    else { rect(c, hair, -6, top + 3, 1, 9); rect(c, hair, -5, top + 3, 3, 1); rect(c, accent, 3, top + 2, 2, 2); }
  }
  if (style === 'pony') {
    const x = back ? -3 : 7;
    rect(c, back ? deep : hair, x, top + 2, 3, 8); rect(c, back ? deep : hair, x + 1, top + 10, 2, 2);
    rect(c, accent, back ? -3 : 5, top + 2, back ? 3 : 2, 2);
    if (!back) rect(c, hair, -5, top + 3, 4, 1);
  }
  if (style === 'braid') {
    const x = back ? -1 : 4;
    if (!back) rect(c, hair, -5, top + 3, 3, 1);
    for (let i = 0; i < 4; i++) { rect(c, hair, x, top + 6 + i * 2, 3, 2); rect(c, deep, x + (i % 2) * 2, top + 7 + i * 2, 1, 1); rect(c, deep, x + 1, top + 6 + i * 2, 1, 1); }
    rect(c, accent, x, top + 14, 3, 1); rect(c, hair, x, top + 15, 3, 1);
  }
  if (style === 'bob') {
    rect(c, hair, 4, top + 3, 3, 7); rect(c, hair, -6, top + 2, 1, 7);
    if (back) rect(c, hair, -6, top + 3, 12, 7); else rect(c, hair, -5, top + 3, 9, 1);
  }
  if (style === 'bun') {
    rect(c, hair, -2, top - 4, 6, 4); rect(c, accent, -1, top - 1, 4, 1);
    if (!back) rect(c, hair, -5, top + 3, 2, 2);
  }
  if (style === 'curls') {
    rect(c, hair, -3, top - 2, 7, 2); rect(c, hair, -5, top - 1, 11, 2);
    rect(c, hair, -7, top + 1, 2, 7); rect(c, hair, -6, top + 8, 1, 2); rect(c, hair, 5, top + 1, 3, 8); rect(c, hair, 4, top + 9, 3, 2);
    if (back) rect(c, hair, -6, top + 5, 12, 6); else rect(c, accent, 4, top + 1, 2, 2);
    for (const [x, y] of back ? [[-4, 2], [0, 4], [3, 1], [-2, 7], [4, 7], [-5, 6], [1, 9]] : [[-2, -1], [2, -1], [-4, 1], [0, 1], [6, 4], [5, 7], [6, 9]]) rect(c, deep, x, top + y, 1, 1);
  }
  if (style === 'scarf') {
    rect(c, hair, -5, top + 9, 11, 3); rect(c, hair, 4, top + 3, 2, 8); rect(c, deep, -4, top + 11, 9, 1);
    if (back) { rect(c, hair, -4, top + 11, 9, 3); rect(c, deep, 0, top + 12, 1, 3); }
    else { rect(c, hair, -5, top + 3, 1, 7); rect(c, deep, 0, top + 12, 3, 2); }
  }
  // Kulağı açıkta olanların küpesi
  if (['pony', 'bun'].includes(style)) rect(c, '#ffd257', back ? 5 : 4, top + (back ? 8 : 7), 1, 2);
}

function head(c, look, top, back, eyes, mouth) {
  const { skin } = look, hair = look.style === 'scarf' ? look.accent : look.hair;
  const tuft = look.style === 'cap' ? look.cap : hair;
  rect(c, hair, -4, top, 9, 10);
  rect(c, hair, -5, top + 1, 11, 8);
  rect(c, shade(hair, 1.22), -3, top + 1, 4, 1);
  if (back) {
    rect(c, skin, 4, top + 5, 2, 3);
    rect(c, skin, -1, top + 9, 4, 1);
  } else {
    rect(c, skin, -5, top + 4, 9, 5);
    rect(c, skin, -4, top + 9, 8, 1);
    rect(c, skin, 4, top + 5, 1, 2);
    if (eyes === 'closed') { rect(c, INK, -4, top + 6, 2, 1); rect(c, INK, 0, top + 6, 2, 1); }
    else { rect(c, INK, -3, top + 5 + (eyes === 'down' ? 1 : 0), 1, 2); rect(c, INK, 1, top + 5 + (eyes === 'down' ? 1 : 0), 1, 2); }
    rect(c, shade(skin, 0.86), -4, top + 8, 1, 1);
    rect(c, shade(skin, 0.86), 2, top + 8, 1, 1);
    if (look.beard) rect(c, shade(hair, 0.9), -4, top + 8, 8, 2);
    if (look.woman) {
      if (eyes !== 'closed') for (const x of [-4, 2]) rect(c, INK, x, top + 6 + (eyes === 'down' ? 1 : 0), 1, 1);
      rect(c, '#d2566c', -2, top + 8, 2, 1);
    }
    if (mouth) rect(c, '#7a2f35', -2, top + 8, mouth === 'wide' ? 3 : 2, mouth === 'wide' ? 2 : 1);
    if (look.glasses) {
      rect(c, '#1d1a26', -4, top + 5, 3, 1); rect(c, '#1d1a26', 0, top + 5, 3, 1); rect(c, '#1d1a26', -1, top + 6, 1, 1);
    }
  }
  if (look.woman) locks(c, look, hair, top, back);
  if (look.style === 'curly') {
    for (const x of [-5, -2, 1, 4]) rect(c, hair, x, top - 1, 2, 2);
    rect(c, hair, -6, top + 2, 1, 4); rect(c, hair, 6, top + 2, 1, 5);
  }
  if (look.style === 'side' && !back) rect(c, hair, -5, top + 3, 5, 2);
  if (look.style === 'cap') {
    rect(c, tuft, -5, top, 11, 4); rect(c, tuft, -4, top - 1, 9, 1);
    rect(c, shade(tuft, 0.75), back ? 5 : -8, top + 3, back ? 3 : 6, 1);
  }
  if (look.headphones) {
    rect(c, '#3b3b4a', -4, top - 1, 9, 1); rect(c, '#e9e4da', 5, top + 4, 2, 4);
  }
}

// Ekrandaki ekibin sohbet duruşları (crew.js); oyun oynayanlar da sevinir ve bekler (games.js). İki kare, konuşurken ağız da oynar.
const CHAT = ['stand', 'listen', 'talk', 'laugh', 'cheer', 'dance', 'wait'];

/** pose: walk | coffee | play | pong | dart | greet (ayakta el sallar) | CHAT'tekiler | type | ponder | wave | watch | sleep | read | console | laptop (yerde). Yüz sol-aşağı, sırt sağ-yukarı bakar. */
function person(look, pose, frame, back) {
  return sprite(`p:${look.key}:${pose}:${frame}:${back}`, 40, 52, 20, 46, (c) => {
    const { shirt, skin, outfit } = look;
    const dark = shade(shirt, 0.8);
    const shoe = '#3a2f38';
    const seated = !['walk', 'coffee', 'play', 'pong', 'dart', 'greet', ...CHAT].includes(pose);
    const hip = seated ? -7 : -8;
    // Etekliler çıplak bacaklı, örtülüler uzun etekli.
    const skirt = outfit === 'dress' ? shirt : outfit === 'skirt' ? look.pants : null, modest = look.style === 'scarf';
    const pants = skirt && !modest ? skin : look.pants;
    if (!seated) {
      const step = pose === 'walk' ? [0, 2, 0, -2][frame] : pose === 'dance' ? [2, -2][frame] : pose === 'wait' ? frame : 0;
      rect(c, pants, -3, hip, 3, 6 - Math.max(0, step)); rect(c, shoe, -4, -2 - Math.max(0, step), 4, 2);
      rect(c, shade(pants, 0.85), 1, hip, 3, 6 - Math.max(0, -step)); rect(c, shoe, 0, -2 - Math.max(0, -step), 4, 2);
    } else if (!back) {
      rect(c, pants, -6, hip, 9, 3); rect(c, pants, -7, hip + 2, 3, 4); rect(c, shade(pants, 0.85), -2, hip + 2, 3, 4);
      rect(c, shoe, -8, -1, 4, 2); rect(c, shoe, -3, -1, 4, 2);
      if (skirt) { rect(c, skirt, -7, hip, 10, modest ? 6 : 4); rect(c, shade(skirt, 0.8), -7, hip + (modest ? 5 : 3), 10, 1); }
    }
    const bob = (pose === 'walk' && frame % 2) || (['sleep', 'laugh'].includes(pose) && frame) ? 1 : 0;
    const chest = hip - 9 + bob;
    rect(c, shirt, -4, chest, 9, 9 - bob);
    rect(c, dark, 3, chest + 1, 2, 8 - bob);
    if (!back) rect(c, shade(shirt, 1.25), -3, chest + 1, 3, 1);
    if (skirt && !seated) {
      const sway = pose === 'walk' ? [0, 1, 0, -1][frame] : pose === 'dance' ? [1, -1][frame] : 0;
      rect(c, skirt, -5, hip - 1, 11, 2); rect(c, skirt, -6 + sway, hip + 1, 13, modest ? 5 : 3);
      rect(c, shade(skirt, 0.8), 3, hip, 3 + Math.max(0, sway), modest ? 6 : 4); rect(c, shade(skirt, 0.8), -6 + sway, hip + (modest ? 5 : 3), 13, 1);
      rect(c, outfit === 'dress' ? look.accent : shade(skirt, 0.7), -4, hip - 2, 9, 1);
    }
    if (look.woman && !back) rect(c, skin, -2, chest, 3, 1);

    if (pose === 'walk') {
      const swing = [0, 1, 0, -1][frame];
      rect(c, dark, -6, chest + 1, 2, 5 + swing); rect(c, skin, -6, chest + 6 + swing, 2, 2);
      rect(c, dark, 5, chest + 1, 2, 5 - swing); rect(c, skin, 5, chest + 6 - swing, 2, 2);
    }
    const nod = pose === 'sleep' || (pose === 'listen' && frame) ? 1 : 0;
    head(c, look, chest - 10 + nod, back,
      ['sleep', 'laugh', 'dance'].includes(pose) || (pose === 'stand' && frame) ? 'closed' : ['watch', 'laptop', 'read', 'console'].includes(pose) ? 'down' : 'open',
      pose === 'laugh' || pose === 'cheer' ? 'wide' : pose === 'talk' && frame ? 'small' : null);

    if (pose === 'play') {
      const reach = (y, color, w) => { rect(c, color, back ? 4 : -3 - w, y, w, 2); rect(c, skin, back ? 4 + w : -5 - w, y - (color === shirt ? frame : -frame), 2, 2); };
      reach(chest + 2, shirt, 4); reach(chest + 5, dark, 3);
    }
    // Oyunda ve koltukta: `to` baktığı yana göre x verir.
    const to = (x, wide) => (back ? x : 1 - x - wide);
    if (pose === 'pong') {
      // hazır, geri alış, vuruş
      const [x, y] = [[7, 3], [5, 6], [9, -1]][frame];
      rect(c, dark, to(-6, 2), chest + 2, 2, 4); rect(c, skin, to(-6, 2), chest + 6, 2, 2);
      rect(c, shirt, to(4, x - 3), chest + 2, x - 3, 2); rect(c, skin, to(x, 2), chest + y, 2, 2);
      rect(c, '#8a4f35', to(x + 1, 2), chest + y - 1, 2, 1); rect(c, '#d8412f', to(x + 1, 4), chest + y - 6, 4, 5); rect(c, '#f0705c', to(x + 2, 1), chest + y - 5, 1, 3);
    }
    if (pose === 'dart') {
      rect(c, dark, to(-6, 2), chest + 2, 2, 4); rect(c, skin, to(-6, 2), chest + 6, 2, 2);
      if (frame) { rect(c, shirt, to(4, 5), chest, 5, 2); rect(c, skin, to(9, 2), chest - 1, 2, 2); }
      else { rect(c, shirt, to(4, 4), chest + 1, 4, 2); rect(c, shirt, to(6, 2), chest - 3, 2, 4); rect(c, skin, to(6, 2), chest - 5, 2, 2); rect(c, '#f4f4fa', to(8, 3), chest - 5, 3, 1); rect(c, '#5ac8ff', to(4, 2), chest - 6, 2, 3); }
    }
    if (pose === 'read') {
      rect(c, shirt, -6, chest + 3, 2, 3); rect(c, dark, 3, chest + 3, 2, 3);
      rect(c, look.mug, -9, chest + 3, 12, 6); rect(c, '#fffaf0', -8, chest + 2, 5, 6); rect(c, '#efe6d6', -2, chest + 2, 4, 6);
      for (const y of [3, 5]) { rect(c, '#b9b0a0', -7, chest + y, 3, 1); rect(c, '#b9b0a0', -1, chest + y, 2, 1); }
      if (frame) rect(c, '#fffdf6', -4, chest, 3, 7);
      rect(c, skin, -10, chest + 6, 2, 2); rect(c, skin, 2, chest + 6, 2, 2);
    }
    if (pose === 'console') {
      rect(c, shirt, -6, chest + 3, 2, 3); rect(c, dark, 3, chest + 3, 2, 3);
      rect(c, '#3b3b4a', -8, chest + 4, 10, 4); rect(c, frame ? '#8ff3e0' : '#b7a4ff', -6, chest + 5, 6, 2); rect(c, frame ? '#ffd257' : '#fff', frame ? -3 : -5, chest + 5, 1, 1);
      rect(c, skin, -9, chest + 5 + frame, 2, 2); rect(c, skin, 1, chest + 6 - frame, 2, 2);
    }
    if (pose === 'type') {
      rect(c, shirt, 4, chest + 2, 5, 2); rect(c, skin, 9, chest + 1 + frame, 2, 2);
      rect(c, dark, 3, chest + 4, 6, 2); rect(c, skin, 8, chest + 4 - frame, 2, 2);
    }
    if (pose === 'ponder') {
      rect(c, shirt, 4, chest + 2, 4, 2); rect(c, shirt, 6, chest - 2, 2, 4); rect(c, skin, 5, chest - 4 + frame, 3, 2);
    }
    if (pose === 'wave' || pose === 'greet') {
      rect(c, shirt, 5, chest - 6, 2, 9); rect(c, skin, 5 + frame * 3, chest - 11, 3, 4); rect(c, skin, 5 + frame, chest - 8, 2, 2);
      rect(c, dark, -6, chest + 2, 2, 5); rect(c, skin, -6, chest + 7, 2, 2);
    }
    // Kollar: (omuz, el) çiftleri; sol taraf yüzün baktığı yöndür.
    const arms = (left, right) => [[-6, shirt, left], [5, dark, right]].forEach(([x, sleeve, [y, h, hx, hy]]) => { rect(c, sleeve, x, chest + y, 2, h); rect(c, skin, x + hx, chest + hy, 2, 2); });
    if (pose === 'stand' || pose === 'listen') arms([2, 4, 0, 6], [2, 4, 0, 6]);
    if (pose === 'talk') arms(frame ? [2, 3, -2, 1] : [2, 3, -2, 4], [2, 4, 0, 6]);
    if (pose === 'laugh') arms([2, 3, 2, 5], [2, 3, -2, 5]);
    if (pose === 'wait') arms([2, 4, 1, 6], [2, 4, -1, 6]);
    if (pose === 'cheer') arms([-5, 9, -frame, -7], [-5, 9, frame, -7]);
    if (pose === 'dance') arms(frame ? [-4, 7, -1, -6] : [2, 3, -2, 4], frame ? [2, 3, 2, 4] : [-4, 7, 1, -6]);
    if (pose === 'watch') {
      rect(c, dark, 3, chest + 3, 2, 4); rect(c, shirt, -6, chest + 3, 8, 2); rect(c, skin, -8, chest + 2, 2, 3);
      rect(c, '#f7e08a', -6, chest + 2, 2, 3);
    }
    if (pose === 'laptop') {
      rect(c, '#777690', -9, hip - 1, 8, 1); rect(c, '#5b5a70', -11, hip - 7, 2, 7); rect(c, '#8ff3e0', -9, hip - 6, 1, 4);
      rect(c, dark, 3, chest + 3, 2, 4); rect(c, shirt, -4, chest + 4, 5, 2); rect(c, skin, -7 + frame, chest + 6, 2, 1); rect(c, skin, -4 - frame, chest + 6, 2, 1);
    }
    if (pose === 'sleep') { rect(c, dark, -5, chest + 4, 9, 2); rect(c, skin, -2, chest + 4, 3, 2); }
    if (pose === 'coffee') {
      const lift = frame ? 4 : 0;
      rect(c, dark, 5, chest + 2, 2, 6);
      rect(c, shirt, -6, chest + 2, 2, 3); rect(c, skin, -7, chest + 4 - lift, 2, 2); rect(c, '#fbf7ee', -10, chest + 3 - lift, 3, 4);
      rect(c, look.mug, -10, chest + 4 - lift, 3, 1);
    }
  });
}

// ---------------------------------------------------------------- robotlar

const ROBOT_COLORS = { reviewer: '#a477d6', tester: '#5fbf7a', 'web-fetch': '#4fa3dd', Explore: '#f0a245', Plan: '#e2718f' };

function robot(role, frame, back, moving) {
  const color = ROBOT_COLORS[role] || '#8fb0b8';
  return sprite(`r:${color}:${role}:${frame}:${back}:${moving}`, 36, 40, 18, 34, (c) => {
    const y = moving && frame % 2 ? 1 : 0;
    rect(c, '#4a4658', -5, -4, 11, 4); rect(c, '#6d687e', -4 + (frame % 2) * 2, -3, 2, 2); rect(c, '#6d687e', 1 + (frame % 2) * 2, -3, 2, 2);
    rect(c, shade(color, 0.85), -4, -11 - y, 9, 7); rect(c, shade(color, 0.68), 3, -11 - y, 2, 7);
    rect(c, color, -6, -22 - y, 13, 11); rect(c, shade(color, 1.3), -5, -21 - y, 7, 1); rect(c, shade(color, 0.75), 5, -21 - y, 2, 9);
    rect(c, '#d8d2e2', 0, -26 - y, 1, 4); rect(c, frame % 2 ? '#ff6b5e' : '#ffd257', -1, -28 - y, 3, 2);
    if (back) {
      for (const x of [-3, 0, 3]) rect(c, shade(color, 0.6), x, -18 - y, 1, 4);
    } else {
      rect(c, '#251f33', -5, -19 - y, 9, 6); rect(c, '#8ff3e0', -3, -17 - y, 2, 2); rect(c, '#8ff3e0', 1, -17 - y, 2, 2);
    }
    const hand = frame % 2;
    if (moving) { rect(c, '#d8d2e2', -6, -9 - y, 2, 4); rect(c, '#d8d2e2', 5, -9 - y, 2, 4); }
    else { rect(c, '#d8d2e2', 5, -9, 5, 2); rect(c, '#fff', 9, -10 + hand, 2, 2); rect(c, '#fff', 7, -8 - hand, 2, 2); }
    if (role === 'reviewer') { rect(c, '#fff', 7, -20 - y, 4, 4); rect(c, '#9fd8f0', 8, -19 - y, 2, 2); rect(c, '#c98a4b', 6, -16 - y, 2, 3); }
    if (role === 'tester') { rect(c, '#e8f6ff', 8, -20 - y, 2, 3); rect(c, '#e8f6ff', 7, -17 - y, 4, 4); rect(c, '#ff7bb0', 7, -15 - y, 4, 2); }
  });
}

// ---------------------------------------------------------------- ekranlar

const SCREEN_W = 22, SCREEN_H = 13;
const CODE = ['#7fd1ff', '#ffc86b', '#c79bff', '#8ee59a', '#ff8f8f'];

const SCREENS = {
  code(c, f) {
    rect(c, '#1f2335', 0, 0, 22, 13);
    for (let i = 0; i < 6; i++) {
      const n = (i * 7 + 3) % 5, shown = i === 5 ? 3 + f * 3 : 20;
      const indent = 1 + (i % 3) * 2;
      rect(c, CODE[n], indent, 1 + i * 2, Math.min(shown, 4 + (i % 2) * 2), 1);
      if (shown > 8) rect(c, CODE[(n + 2) % 5], indent + 6, 1 + i * 2, 3 + ((i * 5) % 6), 1);
    }
  },
  terminal(c, f) {
    rect(c, '#12161a', 0, 0, 22, 13);
    for (let i = 0; i < 5; i++) { rect(c, '#58e07f', 1, 1 + i * 2, 1, 1); rect(c, '#b8d8c0', 3, 1 + i * 2, 5 + ((i + f) * 5) % 12, 1); }
    if (f % 2) rect(c, '#58e07f', 3, 11, 2, 1);
  },
  test(c, f) {
    rect(c, '#152019', 0, 0, 22, 13);
    for (let i = 0; i < 5; i++) {
      const done = i <= f;
      rect(c, done ? '#4fe07a' : '#5a6b60', 1, 1 + i * 2, 2, 1);
      rect(c, done ? '#c9f5d4' : '#5a6b60', 5, 1 + i * 2, 8 + ((i * 5) % 7), 1);
    }
    rect(c, '#2d4034', 1, 11, 20, 1); rect(c, '#4fe07a', 1, 11, 5 + f * 5, 1);
  },
  build(c, f) {
    rect(c, '#231c2e', 0, 0, 22, 13); rect(c, '#56486b', 3, 8, 16, 3); rect(c, '#ffb545', 3, 8, 4 + f * 4, 3);
    rect(c, '#ffb545', 9 + (f % 2), 2, 4, 4); rect(c, '#231c2e', 10 + (f % 2), 3, 2, 2);
  },
  read(c, f) {
    rect(c, '#efe9da', 0, 0, 22, 13);
    for (let i = 0; i < 6; i++) rect(c, i === f + 1 ? '#e0a63a' : '#a39c8c', 2, 1 + i * 2, 11 + ((i * 7) % 7), 1);
  },
  browser(c, f) {
    rect(c, '#fdfdfd', 0, 0, 22, 13); rect(c, '#5b8def', 0, 0, 22, 3); rect(c, '#fff', 5, 1, 13, 1);
    rect(c, '#ffd0a6', 2, 5, 8, 6); rect(c, '#c4cad6', 12, 5, 8, 1); rect(c, '#c4cad6', 12, 7, 6, 1); rect(c, '#48b87c', 12, 9, 5, 2);
    const p = [[4, 6], [9, 8], [13, 10], [15, 9]][f]; rect(c, '#111', p[0], p[1], 2, 2); rect(c, '#111', p[0], p[1], 1, 3);
  },
  board(c, f) {
    rect(c, '#dfe6f3', 0, 0, 22, 13); rect(c, '#2f6fde', 0, 0, 22, 2);
    [0, 1, 2].forEach((i) => rect(c, '#c6d0e4', 1 + i * 7, 3, 6, 9));
    rect(c, '#fff', 2, 4, 4, 2); rect(c, '#fff', 2, 7, 4, 2); rect(c, '#fff', 16, 4, 4, 2);
    rect(c, '#ffd257', [2, 6, 9, 9][f], 10, 4, 2);
  },
  web(c, f) {
    rect(c, '#fdfdfd', 0, 0, 22, 13); rect(c, '#dfe3ea', 3, 1, 16, 3); rect(c, '#4a86e8', 4, 2, 3 + f * 3, 1);
    for (let i = 0; i < 3; i++) { rect(c, '#4a86e8', 3, 6 + i * 2, 9, 1); rect(c, '#c4cad6', 13, 6 + i * 2, 5, 1); }
  },
  chart(c, f) {
    rect(c, '#0f172a', 0, 0, 22, 13);
    [7, 5, 6, 4, 5, 3, 4, 2].forEach((y, i) => {
      if (i > f + 4) return;
      const up = i % 3 !== 1;
      rect(c, up ? '#34d399' : '#f87171', 2 + i * 2 + (i >> 1), y, 2, 4); rect(c, up ? '#34d399' : '#f87171', 2 + i * 2 + (i >> 1), y - 1, 1, 6);
    });
  },
  design(c, f) {
    rect(c, '#fff7ec', 0, 0, 22, 13); rect(c, '#ff8f6b', 2, 2, 6, 6); rect(c, '#5ab8c4', 10, 2 + (f % 2), 5, 5);
    rect(c, '#f2cc4d', 16, 3, 4, 4); rect(c, '#6b6478', 2, 10, 6 + f * 3, 1);
  },
  delegate(c, f) {
    rect(c, '#241f3a', 0, 0, 22, 13); rect(c, '#ffd257', 9, 1, 4, 3);
    [2, 9, 16].forEach((x, i) => { rect(c, '#7d73a8', x + 1, 6, 1, 2); rect(c, i === f % 3 ? '#8ff3e0' : '#7d73a8', x, 8, 4, 3); });
    rect(c, '#7d73a8', 3, 5, 15, 1);
  },
  think(c, f) {
    rect(c, '#2a3550', 0, 0, 22, 13);
    [0, 1, 2].forEach((i) => rect(c, i === f % 3 ? '#fff' : '#6f7fa8', 5 + i * 5, 5 - (i === f % 3 ? 1 : 0), 3, 3));
  },
  waiting(c, f) {
    rect(c, f % 2 ? '#ffb02e' : '#e08a12', 0, 0, 22, 13); rect(c, '#fff', 10, 2, 3, 6); rect(c, '#fff', 10, 9, 3, 2);
  },
  off(c) { rect(c, '#2c3140', 0, 0, 22, 13); rect(c, '#3a4154', 2, 1, 5, 1); rect(c, '#3a4154', 1, 2, 3, 1); },
};
SCREENS.generic = SCREENS.terminal;

const screenFlat = (name, frame) => sprite(`s:${name}:${frame}`, SCREEN_W, SCREEN_H, 0, 0, (c) => (SCREENS[name] || SCREENS.generic)(c, frame), { outline: false });
const screenGlow = { code: '#6d8cff', terminal: '#58e07f', test: '#4fe07a', browser: '#e8f0ff', chart: '#34d399', waiting: '#ffb02e', off: null };

/** Ekran içeriği, sol yüze yatırılmış olarak. */
const skewedScreen = (name, frame) => sprite(`sk:${name}:${frame}`, SCREEN_W, SCREEN_H + 12, 0, 0,
  (c) => skew(c, screenFlat(name, frame).canvas, 0, 0, 1), { outline: false });

// ---------------------------------------------------------------- mobilya

const desk = (tone) => sprite(`desk:${tone}`, 90, 84, 34, 50, (c) => {
  const wood = ['#c98d55', '#b9794a', '#d9a86c'][tone];
  box(c, shade2(wood, 0.8), 0.06, 0.1, 0, 0.12, 0.8, 11); box(c, shade2(wood, 0.8), 1.3, 0.1, 0, 0.55, 0.8, 11);
  rect(c, '#f0d9b0', iso(1.55, 0.9).x - 1, iso(1.55, 0.9).y - 8, 3, 1); rect(c, '#f0d9b0', iso(1.55, 0.9).x - 1, iso(1.55, 0.9).y - 4, 3, 1);
  box(c, wood, 0, 0, 11, 2, 1, 2);
  // monitör
  box(c, '#4b4a5e', 0.85, 0.2, 13, 0.3, 0.25, 4); box(c, '#5b5a70', 0.25, 0.25, 16, 1.5, 0.12, 16);
  // klavye
  box(c, '#e9e4da', 0.45, 0.62, 13, 0.75, 0.24, 1);
});
const SCREEN_AT = { x: iso(0.25, 0.37).x + 1, y: iso(0.25, 0.37).y - 30 };

function shade2(hex, f) {
  const [r, g, b] = shade(hex, f).match(/\d+/g).map(Number);
  return '#' + [r, g, b].map((v) => v.toString(16).padStart(2, '0')).join('');
}

const deskDecor = (look, lampOn) => sprite(`decor:${look.key}:${lampOn}`, 90, 84, 34, 50, (c) => {
  const lamp = iso(1.8, 0.25, 13), item = iso(0.15, 0.75, 13), mug = iso(1.55, 0.75, 13);
  rect(c, '#3e3a4c', lamp.x - 2, lamp.y - 1, 5, 2); rect(c, '#3e3a4c', lamp.x, lamp.y - 11, 1, 10);
  rect(c, lampOn ? '#ffe08a' : look.mug, lamp.x - 4, lamp.y - 14, 7, 3); rect(c, lampOn ? '#fff6cf' : shade(look.mug, 0.8), lamp.x - 5, lamp.y - 11, 9, 1);
  rect(c, look.mug, mug.x - 1, mug.y - 4, 3, 4); rect(c, look.mug, mug.x + 2, mug.y - 3, 1, 2);
  if (look.decor === 0) { rect(c, '#b5603c', item.x - 1, item.y - 3, 4, 3); rect(c, '#4f9e56', item.x - 1, item.y - 7, 4, 4); rect(c, '#74c274', item.x, item.y - 8, 1, 3); }
  if (look.decor === 1) { rect(c, '#e4573d', item.x - 1, item.y - 2, 5, 2); rect(c, '#3f8fd2', item.x - 1, item.y - 4, 5, 2); rect(c, '#f2cc4d', item.x, item.y - 6, 4, 2); }
  if (look.decor === 2) { rect(c, '#ffd84f', item.x - 1, item.y - 5, 4, 5); rect(c, '#ffd84f', item.x - 1, item.y - 7, 3, 3); rect(c, '#f08a2c', item.x - 2, item.y - 6, 1, 1); }
  if (look.decor === 3) { rect(c, '#fdfdfd', item.x - 1, item.y - 6, 5, 6); rect(c, '#8ec9e8', item.x, item.y - 5, 3, 3); }
});

const chairSeat = () => sprite('chair', 40, 40, 20, 28, (c) => {
  rect(c, '#3b3848', -6, -1, 13, 2); rect(c, '#3b3848', -1, -5, 3, 5); box(c, '#54607c', -0.32, -0.32, 4, 0.64, 0.64, 3);
});
const chairBack = (front) => sprite(`chairBack:${front}`, 40, 44, 20, 34, (c) => {
  box(c, '#54607c', -0.32, front ? 0.26 : -0.4, 7, 0.64, 0.1, 9);
});

const sideTable = () => sprite('side', 60, 56, 30, 36, (c) => {
  box(c, '#8a93a8', 0.15, 0.3, 0, 0.1, 0.5, 9); box(c, '#8a93a8', 0.8, 0.3, 0, 0.1, 0.5, 9); box(c, '#dfe4ec', 0.05, 0.2, 9, 0.9, 0.7, 2);
  box(c, '#5b5a70', 0.2, 0.35, 11, 0.6, 0.08, 8); box(c, '#777690', 0.2, 0.45, 11, 0.6, 0.3, 1);
  const s = iso(0.2, 0.43, 18); poly(c, '#8ff3e0', [{ x: s.x + 1, y: s.y }, { x: s.x + 9, y: s.y + 4 }, { x: s.x + 9, y: s.y + 9 }, { x: s.x + 1, y: s.y + 5 }]);
});

// ---------------------------------------------------------------- duvar süsleri (düz)

const doorFlat = (open) => flat(26, 42, (c) => {
  rect(c, '#6b4a3a', 0, 0, 26, 42); rect(c, open ? '#1c1828' : '#b98056', 3, 3, 20, 39);
  if (!open) { rect(c, '#a36e48', 6, 7, 14, 13); rect(c, '#a36e48', 6, 24, 14, 13); rect(c, '#ffd257', 18, 22, 3, 3); }
});

const posterFlat = (kind) => flat(18, 24, (c) => {
  rect(c, '#4a3b4f', 0, 0, 18, 24);
  if (kind === 0) { rect(c, '#f2cc4d', 1, 1, 16, 22); rect(c, '#e4573d', 5, 5, 8, 8); rect(c, '#2b2236', 4, 16, 10, 1); rect(c, '#2b2236', 6, 18, 6, 1); }
  else { rect(c, '#2fa08c', 1, 1, 16, 22); rect(c, '#f1ece2', 3, 12, 12, 8); rect(c, '#f1ece2', 6, 6, 6, 6); rect(c, '#2b2236', 7, 8, 1, 2); rect(c, '#2b2236', 10, 8, 1, 2); }
});

const clockFlat = (hour) => flat(15, 15, (c) => {
  rect(c, '#4a3b4f', 3, 0, 9, 15); rect(c, '#4a3b4f', 0, 3, 15, 9); rect(c, '#4a3b4f', 1, 1, 13, 13);
  rect(c, '#fffaf0', 3, 2, 9, 11); rect(c, '#fffaf0', 2, 3, 11, 9);
  const hand = (turn, length, color) => { for (let i = 0; i <= length; i++) rect(c, color, Math.round(7 + Math.sin(turn * 2 * Math.PI) * i), Math.round(7 - Math.cos(turn * 2 * Math.PI) * i), 1, 1); };
  hand((hour % 12) / 12, 3, INK); hand(hour % 1, 5, '#c8452f');
});
