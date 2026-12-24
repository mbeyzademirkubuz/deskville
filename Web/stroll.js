// Ofis önde değilken ekranda gezen karakterin resimleri. Nerede duracağına ve ne diyeceğine uygulama karar verir (Stroll.swift).
const stroll = (() => {
  // Bütün duruşlar aynı boyda; ayak hep aynı noktada. Uygulama 2 kat büyütür, sağa giderken aynalar.
  const W = 60, H = 80, FOOT = { x: 30, y: 76 };
  const TONES = {
    waiting: { fill: '#ffb02e', ink: '#2b2236', soft: '#6b4310' },
    stuck: { fill: '#e4573d', ink: '#fffdf6', soft: '#ffe0d8' },
    calm: { fill: '#fffdf6', ink: '#2b2236', soft: '#6d6480' },
  };
  const every = (count) => Array.from({ length: count }, (_, i) => i);

  function shot(art, more) {
    const canvas = canvasOf(W, H), c = canvas.getContext('2d');
    c.globalAlpha = 0.22; c.fillStyle = '#1c1430';
    c.beginPath(); c.ellipse(FOOT.x, FOOT.y, 9, 3, 0, 0, 7); c.fill();
    c.globalAlpha = 1;
    stamp(c, art, FOOT.x, FOOT.y);
    more?.(c);
    return canvas.toDataURL();
  }

  /** Arkada ne olduğu bilinmediği için ofistekinden farklı: beyaz harfin koyu gölgesi var. */
  function zzz(c, t) {
    for (const [i, size] of [[0, 5], [1, 4]]) {
      const rise = (t + i * 15) % 30, x = FOOT.x + 8 + Math.floor(rise / 5), y = FOOT.y - 28 - Math.floor(rise / 2);
      c.globalAlpha = 1 - rise / 32;
      for (const [color, shift] of [[INK, 1], ['#fff', 0]]) {
        rect(c, color, x + shift, y + shift, size, 1); rect(c, color, x + shift, y + shift + size - 1, size, 1);
        for (let k = 1; k < size - 1; k++) rect(c, color, x + shift + size - 1 - k, y + shift + k, 1, 1);
      }
    }
    c.globalAlpha = 1;
  }

  /** Bir ajanın bütün duruşları: { duruş: { frames: [resim], ms } }. `role` yalnızca robotlarda dolu. */
  function figure(id, role) {
    const look = lookOf(id);
    const pose = (name, frame) => (role ? robot(role, frame % 4, false, name === 'walk') : person(look, name, frame, false));
    const loop = (name, ms, order, more) => ({ ms, frames: order.map((frame, i) => shot(pose(name, frame), more && ((c) => more(c, i)))) });
    return {
      walk: loop('walk', 120, [0, 1, 2, 3]),
      stand: loop('walk', 1000, [0]),
      wave: loop('greet', 260, [0, 1]),
      work: loop('laptop', 200, [0, 1, 0, 1, 1, 0, 0, 0]),
      watch: loop('watch', 1000, [0]),
      coffee: loop('coffee', 700, [0, 0, 0, 1, 0, 0]),
      play: loop('play', 280, [0, 1]),
      sleep: loop('sleep', 200, every(15).map((i) => (i < 8 ? 0 : 1)), (c, i) => zzz(c, i * 2)),
      stuck: loop('watch', 130, every(25).map(() => 0), (c, i) => drawSmoke(FOOT, i, -1, c)),
    };
  }

  /** Konuşma balonu: büyük satır, altında küçük satır. Ucu alt ortadadır. Ölçüler ekran noktası, resim iki kat keskin. */
  function bubble(title, detail, tone) {
    const { fill, ink, soft } = TONES[tone] || TONES.calm, font = (px) => `600 ${px}px ui-monospace, Menlo, Consolas, monospace`;
    const probe = canvasOf(1, 1).getContext('2d');
    const clip = (text, px) => {
      probe.font = font(px);
      if (probe.measureText(text).width <= 230) return text;
      while (text && probe.measureText(text + '…').width > 230) text = text.slice(0, -1);
      return text.trimEnd() + '…';
    };
    const width = (text, px) => { probe.font = font(px); return probe.measureText(text).width; };
    title = clip(title, 13); detail = clip(detail, 10);
    const w = 2 * Math.ceil((Math.max(width(title, 13), width(detail, 10)) + 24) / 2), h = detail ? 41 : 26, tail = 8;
    const canvas = canvasOf(w * 2, (h + tail) * 2), c = canvas.getContext('2d'), mid = w / 2;
    c.scale(2, 2);
    rect(c, INK, 0, 2, w, h - 4); rect(c, INK, 2, 0, w - 4, h); rect(c, INK, mid - 5, h, 10, 4); rect(c, INK, mid - 3, h + 4, 6, 4);
    rect(c, fill, 2, 4, w - 4, h - 8); rect(c, fill, 4, 2, w - 8, h - 4); rect(c, fill, mid - 3, h - 2, 6, 6); rect(c, fill, mid - 1, h + 4, 2, 2);
    c.textAlign = 'center'; c.textBaseline = 'middle';
    c.font = font(13); c.fillStyle = ink; c.fillText(title, mid, 14);
    c.font = font(10); c.fillStyle = soft; if (detail) c.fillText(detail, mid, 29);
    return { image: canvas.toDataURL(), width: w, height: h + tail };
  }

  return { figure, bubble };
})();
