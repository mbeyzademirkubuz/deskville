// Ofis önde değilken ekranda takılan ekibin resimleri. Nerede duracaklarına ve ne diyeceklerine uygulama karar verir (Crew.swift).
const crew = (() => {
  // Bütün duruşlar aynı boyda; ayak hep aynı noktada. Uygulama 2 kat büyütür, sağa giderken aynalar.
  const W = 60, H = 80, FOOT = { x: 30, y: 76 };
  const TONES = {
    waiting: { fill: '#ffb02e', ink: '#2b2236', soft: '#6b4310' },
    stuck: { fill: '#e4573d', ink: '#fffdf6', soft: '#ffe0d8' },
    calm: { fill: '#fffdf6', ink: '#2b2236', soft: '#6d6480' },
  };
  const every = (count) => Array.from({ length: count }, (_, i) => i);

  function shot(art, more, dx = 0, dy = 0) {
    const canvas = canvasOf(W, H), c = canvas.getContext('2d');
    c.globalAlpha = 0.22; c.fillStyle = '#1c1430';
    c.beginPath(); c.ellipse(FOOT.x, FOOT.y, 9, 3, 0, 0, 7); c.fill();
    c.globalAlpha = 1;
    stamp(c, art, FOOT.x + dx, FOOT.y + dy);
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

  /** Seni bekleyenin başındaki ünlem; ufak ufak zıplar. */
  function alarm(c, i) {
    const x = FOOT.x - 1, y = FOOT.y - 45 - (i % 2);
    rect(c, INK, x - 1, y - 1, 5, 8); rect(c, INK, x - 1, y + 6, 5, 5);
    rect(c, '#ffb02e', x, y, 3, 6); rect(c, '#ffb02e', x, y + 7, 3, 3);
  }

  function notes(c, i) {
    for (const [side, late] of [[-14, 0], [11, 4]]) {
      const t = (i + late) % 8, x = FOOT.x + side + (t % 2), y = FOOT.y - 24 - t * 2;
      c.globalAlpha = 1 - t / 10;
      for (const [color, shift] of [[INK, 1], ['#fff', 0]]) { rect(c, color, x + shift, y + shift + 5, 3, 2); rect(c, color, x + shift + 2, y + shift, 1, 6); rect(c, color, x + shift + 3, y + shift, 2, 2); }
    }
    c.globalAlpha = 1;
  }

  function confetti(c, i) {
    for (let n = 0; n < 12; n++) {
      const t = (i * 3 + n * 5) % 24, x = FOOT.x - 22 + ((n * 17) % 45) + (t % 3), y = FOOT.y - 52 + t * 2;
      rect(c, SHIRT[n % SHIRT.length], x, y, 2, n % 2 ? 1 : 2);
    }
  }

  /** Bir ajanın bütün duruşları: { duruş: { frames: [resim], ms } }. `role` yalnızca robotlarda dolu. */
  function figure(id, role) {
    const look = staff.look(id);
    const pose = (name, frame) => (role ? robot(role, frame % 4, false, name === 'walk') : person(look, name, frame, false));
    // Robotun kolu bacağı insanınki gibi oynamaz; o zıplayıp sallanarak katılır: `hop` ve `sway` karelere göre kayma.
    const loop = (name, ms, order, more, { hop = [0], sway = [0] } = {}) => ({ ms, frames: order.map((frame, i) =>
      shot(pose(name, frame), more && ((c) => more(c, i)), sway[i % sway.length], -hop[i % hop.length])) });
    const nods = role ? { hop: [0, 1] } : {};
    return {
      walk: loop('walk', 120, [0, 1, 2, 3]),
      stand: loop('stand', 180, every(20).map((i) => (i === 19 ? 1 : 0))),
      listen: loop('listen', 220, [0, 0, 0, 0, 0, 1, 0, 1, 0, 0, 0, 0]),
      talk: loop('talk', 170, [0, 1, 0, 1, 1, 0, 1, 0, 0], null, nods),
      laugh: loop('laugh', 130, [0, 1], null, nods),
      cheer: loop('cheer', 130, every(8).map((i) => i % 2), confetti, { hop: [0, 3, 5, 3] }),
      dance: loop('dance', 260, every(8).map((i) => i % 2), notes, { hop: [0, 1], sway: [-2, 2] }),
      wave: loop('greet', 260, [0, 1], null, nods),
      call: loop('greet', 260, [0, 1], alarm),
      wait: loop('wait', 240, [0, 1, 0, 1, 0, 0, 0, 0], alarm),
      work: loop('laptop', 200, [0, 1, 0, 1, 1, 0, 0, 0]),
      watch: loop('watch', 1000, [0]),
      coffee: loop('coffee', 700, [0, 0, 0, 1, 0, 0]),
      play: loop('play', 280, [0, 1]),
      sleep: loop('sleep', 200, every(15).map((i) => (i < 8 ? 0 : 1)), (c, i) => zzz(c, i * 2)),
      stuck: loop('watch', 130, every(25).map(() => 0), (c, i) => drawSmoke(FOOT, i, -1, c)),
    };
  }

  /** Konuşma balonu: söz, altında küçük yazı; ikisi de en çok iki satır. Ucu alt ortadadır. Ölçüler ekran noktası, resim iki kat keskin. */
  function bubble(title, detail, tone) {
    const { fill, ink, soft } = TONES[tone] || TONES.calm, font = (px) => `600 ${px}px ui-monospace, Menlo, Consolas, monospace`;
    const probe = canvasOf(1, 1).getContext('2d'), width = (text) => probe.measureText(text).width;
    const wrap = (text, px, room) => {
      probe.font = font(px);
      const lines = [''];
      for (const word of text.split(' ')) {
        const longer = (lines.at(-1) + ' ' + word).trim();
        if (width(longer) <= room || !lines.at(-1)) lines[lines.length - 1] = longer; else lines.push(word);
      }
      if (lines.length > 2) lines.splice(1, lines.length, lines[1] + '…');
      return lines.map((line) => { while (width(line) > room) line = line.replace(/…$/, '').slice(0, -1).trimEnd() + '…'; return line; });
    };
    const rows = [...wrap(title, 13, 190).map((text) => [text, 13, ink, 16]), ...(detail ? wrap(detail, 10, 210).map((text) => [text, 10, soft, 13]) : [])];
    const w = 2 * Math.ceil((Math.max(...rows.map(([text, px]) => { probe.font = font(px); return width(text); })) + 24) / 2);
    const h = 12 + rows.reduce((sum, row) => sum + row[3], 0), tail = 8;
    const canvas = canvasOf(w * 2, (h + tail) * 2), c = canvas.getContext('2d'), mid = w / 2;
    c.scale(2, 2);
    rect(c, INK, 0, 2, w, h - 4); rect(c, INK, 2, 0, w - 4, h); rect(c, INK, mid - 5, h, 10, 4); rect(c, INK, mid - 3, h + 4, 6, 4);
    rect(c, fill, 2, 4, w - 4, h - 8); rect(c, fill, 4, 2, w - 8, h - 4); rect(c, fill, mid - 3, h - 2, 6, 6); rect(c, fill, mid - 1, h + 4, 2, 2);
    c.textAlign = 'center'; c.textBaseline = 'middle';
    let y = 6;
    for (const [text, px, color, tall] of rows) { c.font = font(px); c.fillStyle = color; c.fillText(text, mid, y + tall / 2); y += tall; }
    return { image: canvas.toDataURL(), width: w, height: h + tail };
  }

  return { figure, bubble };
})();
