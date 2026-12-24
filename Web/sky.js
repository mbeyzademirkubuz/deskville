// Pencereden görünen gökyüzü ve odanın ışığı, saate göre.
const SKY_KEYS = [
  // saat, üst, alt, oda tonu, lamba
  [0, '#0d1233', '#27305f', '#7f86c9', 1],
  [5.5, '#141a44', '#3b3f78', '#858bcb', 1],
  [7, '#5a6bb0', '#ffb58a', '#e3c3c4', 0.5],
  [8.5, '#6fb7ee', '#d6f0fb', '#ffffff', 0],
  [16, '#6fb7ee', '#e2f2f4', '#ffffff', 0],
  [17.5, '#5a68ab', '#ff9d62', '#f2c9b4', 0.5],
  [19, '#1a2052', '#5a4a86', '#8d8fce', 1],
  [24, '#0d1233', '#27305f', '#7f86c9', 1],
];

const channels = (hex) => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16));
const blend = (a, b, t) => '#' + channels(a).map((v, i) => Math.round(v + (channels(b)[i] - v) * t).toString(16).padStart(2, '0')).join('');

function daylight(hour) {
  const next = SKY_KEYS.findIndex((key) => key[0] > hour);
  const a = SKY_KEYS[next - 1], b = SKY_KEYS[next];
  const t = (hour - a[0]) / (b[0] - a[0]);
  return { top: blend(a[1], b[1], t), bottom: blend(a[2], b[2], t), tint: blend(a[3], b[3], t), lamp: a[4] + (b[4] - a[4]) * t };
}

const SKY_H = 34;
/** Bütün pencerelerin baktığı tek geniş manzara; her pencere kendi dilimini gösterir. */
function paintSky(width, hour, seconds) {
  const light = daylight(hour);
  return flat(width, SKY_H, (c) => {
    for (let y = 0; y < SKY_H; y += 2) rect(c, blend(light.top, light.bottom, y / SKY_H), 0, y, width, 2);
    if (light.lamp > 0.4) {
      for (let i = 0; i < width / 5; i++) {
        const h = hash('star' + i);
        c.globalAlpha = (light.lamp - 0.4) * ((h + Math.floor(seconds / 2)) % 5 ? 1.2 : 0.5);
        rect(c, '#fff', h % width, (h >>> 9) % 18, 1, 1);
      }
      c.globalAlpha = 1;
    }
    // güneş 6-18, ay 18-6 arasında soldan sağa geçer
    const day = hour >= 6 && hour < 18;
    const progress = day ? (hour - 6) / 12 : ((hour + 6) % 24) / 12;
    const x = Math.round(progress * width), y = Math.round(20 - Math.sin(progress * Math.PI) * 15);
    if (day) { rect(c, '#fff3b0', x - 4, y - 3, 9, 7); rect(c, '#fff3b0', x - 3, y - 4, 7, 9); }
    else { rect(c, '#f4f0d8', x - 3, y - 4, 6, 8); rect(c, '#f4f0d8', x - 4, y - 3, 8, 6); rect(c, light.top, x - 1, y - 4, 5, 5); }
    c.globalAlpha = 0.85 - light.lamp * 0.6;
    for (let i = 0; i < width / 60; i++) {
      const cx = Math.round((i * 67 + seconds * 0.6) % (width + 40)) - 20, cy = 4 + ((i * 5) % 11);
      rect(c, '#fff', cx, cy, 14, 3); rect(c, '#fff', cx + 3, cy - 2, 7, 2);
    }
    c.globalAlpha = 1;
    // şehir silueti, akşam pencereleri yanar
    const wall = blend('#7f97b5', '#141632', light.lamp);
    for (let bx = 0, i = 0; bx < width; i++) {
      const h = hash('b' + i), w = 7 + (h % 7), tall = 7 + ((h >>> 5) % 12);
      rect(c, i % 2 ? wall : blend(wall, light.bottom, 0.25), bx, SKY_H - tall, w, tall);
      if (light.lamp > 0.3) {
        for (let wy = SKY_H - tall + 2; wy < SKY_H - 1; wy += 3) for (let wx = bx + 1; wx < bx + w - 1; wx += 3) if (hash(`${wx},${wy}`) % 3) rect(c, '#ffd773', wx, wy, 1, 1);
      }
      bx += w;
    }
  });
}
