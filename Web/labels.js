// Yazıların yeri: isimlik, balon ve yüzler birbirinin üstüne binmez. Sığmayan balon ikona dönüşür.
const ICONS = {
  code: ['001000100', '010000010', '100000001', '010000010', '001000100'],
  terminal: ['100000000', '010000000', '001000000', '010000000', '100011111'],
  test: ['000000001', '000000011', '100000110', '110001100', '011011000', '001110000', '000100000'],
  build: ['0111100', '1111110', '0111100', '0001100', '0001100', '0001100', '0001100'],
  read: ['011101110', '100010001', '101010101', '100010001', '101010101', '111101111'],
  browser: ['1000000', '1100000', '1110000', '1111000', '1111100', '1110000', '1001000'],
  board: ['110110110', '110110110', '110110000', '110110000', '110000000'],
  web: ['0111000', '1000100', '1000100', '1000100', '0111000', '0000110', '0000011'],
  chart: ['000000011', '000000101', '001001000', '010110000', '100000000'],
  design: ['000010000', '000111000', '011111110', '000111000', '000010000'],
  delegate: ['0001000', '0001000', '0111110', '0100010', '1110111', '1110111'],
  think: ['110110110', '110110110'],
  background: ['1111111', '0100010', '0011100', '0001000', '0011100', '0111110', '1111111'],
  waiting: ['11', '11', '11', '11', '00', '11'],
  stuck: ['1000001', '0100010', '0010100', '0001000', '0010100', '0100010', '1000001'],
  trophy: ['111111111', '101111101', '101111101', '011111110', '000111000', '000010000', '000010000', '001111100', '001111100'],
  speaker: ['000100000', '001100010', '111101001', '111100101', '111100101', '111101001', '001100010', '000100000'],
  bell: ['000010000', '000111000', '001111100', '001111100', '001111100', '011111110', '111111111', '000000000', '000111000'],
};

/** Düğmeler için piksel ikon. */
function iconCanvas(name) {
  const rows = ICONS[name], canvas = canvasOf(rows[0].length * 2, rows.length * 2);
  rows.forEach((row, y) => [...row].forEach((on, x) => { if (on === '1') rect(canvas.getContext('2d'), INK, x * 2, y * 2, 2, 2); }));
  return canvas;
}

const hits = (a, b) => a.x < b.x + b.w && b.x < a.x + a.w && a.y < b.y + b.h && b.y < a.y + a.h;
const covered = (a, b) => Math.max(0, Math.min(a.x + a.w, b.x + b.w) - Math.max(a.x, b.x)) * Math.max(0, Math.min(a.y + a.h, b.y + b.h) - Math.max(a.y, b.y)) / (b.w * b.h);

const textWidths = new Map();
function textWidth(c, text, px) {
  const key = px + text;
  if (!textWidths.has(key)) {
    if (textWidths.size > 500) textWidths.clear();
    c.font = `600 ${px}px ui-monospace, Menlo, Consolas, monospace`;
    textWidths.set(key, c.measureText(text).width);
  }
  return textWidths.get(key);
}

/**
 * people: { id, x, y (ayak, ekran pikseli), badge, text, icon, state, robot, waiting, right, walking }
 * screens: önü kapanmasın istenen monitörler. Çizilecek kutuların listesini döner.
 */
function layoutLabels(c, people, screens, zoom, s, area) {
  const boxes = [], taken = [];
  const faces = people.filter((p) => !p.walking).map((p) => ({ owner: p.id, x: p.x - 7 * zoom, y: p.y - (p.robot ? 28 : 27) * zoom, w: 14 * zoom, h: (p.robot ? 15 : 13) * zoom }));
  const free = (rect, id) => !taken.some((t) => hits(rect, t)) && !faces.some((f) => f.owner !== id && hits(rect, f));
  const keep = (box) => { const m = 1.5 * s; boxes.push(box); taken.push({ x: box.x - m, y: box.y - m, w: box.w + 2 * m, h: box.h + 2 * m }); };
  // Önce seni bekleyenler, sonra insanlar, en son robotlar yer seçer.
  const order = [...people].sort((a, b) => !!b.waiting - !!a.waiting || !!a.robot - !!b.robot || a.y - b.y);

  const placeName = (p) => {
    const size = (p.robot ? 9 : 10) * s, h = Math.round(size + 7 * s), w = Math.round(textWidth(c, p.badge, size) + 19 * s);
    const at = (dx, line) => ({ x: Math.round(p.x - w / 2 + dx), y: Math.round(p.y + 3 * s + line * (h + 3 * s)), w, h });
    const box = { kind: 'name', person: p, size };
    const side = w / 2 - 6 * s;
    // Yürüyenin adı sağa sola sıçramaz. Hiçbir yere sığmayan ad gizlenir, üstüne gelince kartta görünür.
    const spots = p.walking ? [at(0, 0)] : [at(0, 0), at(side, 0), at(-side, 0), at(0, 1), at(side, 1), at(-side, 1)];
    const spot = spots.find((rect) => free(rect, p.id)) || (p.waiting && !p.walking && spots[0]);
    if (spot) keep({ ...box, ...spot });
  };

  const placeBubble = (p) => {
    if (!p.text || p.walking) return;
    const size = (p.waiting ? 12 : 10) * s, h = Math.round(size + 7 * s), head = p.y - (p.robot ? 30 : 31) * zoom, reach = 8 * zoom;
    const spots = (w) => {
      const left = p.x + reach - w, right = p.x - reach, middle = p.x - w / 2;
      const xs = w <= reach * 2 ? [middle] : p.right ? [right, middle, left] : [left, middle, right];
      return [0, 1].flatMap((raise) => xs.map((x) => {
        const rect = { x: Math.round(x), y: Math.round(head - 5 * s - h - raise * (h + 4 * s)), w: Math.round(w), h };
        return { ...rect, tail: { x: Math.round(p.x), top: rect.y + h, bottom: Math.round(head) } };
      }));
    };
    const fits = (b, strict) => free(b, p.id) && free({ x: b.tail.x - 3 * s, y: b.tail.top, w: 6 * s, h: b.tail.bottom - b.tail.top }, p.id)
      && (!strict || (!screens.some((m) => covered(b, m) > 0.2) && b.x > area.x && b.x + b.w < area.x + area.w && b.y > area.y));
    const text = spots(textWidth(c, p.text, size) + 10 * s), icon = spots(h + 2 * s);
    const box = { kind: 'bubble', person: p, size };
    const wide = text.find((b) => fits(b, true)) || (p.waiting && text.find((b) => fits(b, false)));
    // Bekleyen kişi hiçbir yere sığmasa da ünlemsiz kalmaz.
    const small = !wide && (icon.find((b) => fits(b, true)) || icon.find((b) => fits(b, false)) || (p.waiting && icon[0]));
    if (wide) keep({ ...box, ...wide });
    else if (small) keep({ ...box, ...small, icon: p.icon });
  };

  const waiting = order.filter((p) => p.waiting), others = order.filter((p) => !p.waiting);
  waiting.forEach(placeName);
  waiting.forEach(placeBubble);
  // Çalışanın ne yaptığı, oyun oynayanın adından önce gelir.
  const idle = (p) => p.state === 'idle';
  others.filter((p) => !p.robot && !p.walking && !idle(p)).forEach(placeName);
  others.filter((p) => p.robot && !p.walking).forEach(placeName);
  others.forEach(placeBubble);
  others.filter((p) => idle(p) && !p.walking).forEach(placeName);
  others.filter((p) => p.walking).forEach(placeName);
  return boxes;
}

function drawLabel(c, box, s, colors, hop = 0) {
  const { x, w, h, tail } = box, y = box.y - hop, px = Math.max(1, Math.round(1.5 * s));
  if (colors.border) { c.fillStyle = colors.border; c.fillRect(x - px, y, w + px * 2, h); c.fillRect(x, y - px, w, h + px * 2); }
  c.fillStyle = colors.fill;
  c.fillRect(x, y, w, h);
  if (tail) {
    const long = tail.bottom - tail.top - 2 * s;
    c.fillStyle = colors.border; c.fillRect(tail.x - 3 * s, y + h, 6 * s, long); c.fillRect(tail.x - 1.5 * s, y + h + long, 3 * s, 2 * s);
    c.fillStyle = colors.fill; c.fillRect(tail.x - 1.5 * s, y + h - px, 3 * s, long);
  }
  if (box.icon) {
    const rows = ICONS[box.icon] || ICONS.terminal, dot = Math.max(1, Math.round(1.2 * s));
    const left = Math.round(x + (w - rows[0].length * dot) / 2), top = Math.round(y + (h - rows.length * dot) / 2);
    c.fillStyle = colors.ink;
    rows.forEach((row, r) => [...row].forEach((on, i) => { if (on === '1') c.fillRect(left + i * dot, top + r * dot, dot, dot); }));
    return;
  }
  if (colors.dot) { c.fillStyle = colors.dot; c.fillRect(x + 5 * s, y + Math.round(h / 2 - 2.5 * s), 5 * s, 5 * s); }
  c.font = `600 ${box.size}px ui-monospace, Menlo, Consolas, monospace`;
  c.textBaseline = 'middle';
  c.fillStyle = colors.ink;
  c.fillText(box.kind === 'name' ? box.person.badge : box.person.text, x + (colors.dot ? 14 : 5) * s, y + h / 2 + 0.5 * s);
}
