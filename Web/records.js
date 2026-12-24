// Bugünün işleri ve rozetler: duvardaki canlı pano, kupa rafı ve ikisini okunur gösteren panel.
const records = { data: { done: 0, minutes: 0, jobs: [], badges: [] } };

// ---------------------------------------------------------------- piksel yazı ve rozet resimleri

/** Panodaki yazı için 5 satırlık harfler. Köşeleri dolu, yoksa duvara yatınca kopuk görünür. */
const GLYPHS = {
  0: '111101101101111', 1: '1101010101', 2: '111001111100111', 3: '111001111001111', 4: '101101111001001', 5: '111100111001111', 6: '111100111101111', 7: '111001001001001', 8: '111101111101111', 9: '111101111001111',
  B: '111101110101111', 'İ': '11111', T: '111010010010010',
};
/** `size`: bir noktanın kenarı. Yazının bittiği yeri döner. */
function pixelText(c, color, text, x, y, size) {
  for (const ch of text) {
    const w = GLYPHS[ch].length / 5;
    [...GLYPHS[ch]].forEach((on, i) => { if (on === '1') rect(c, color, x + (i % w) * size, y + Math.floor(i / w) * size, size, size); });
    if (ch === 'İ') rect(c, color, x, y - 2 * size, size, size);
    x += (w + 1) * size;
  }
  return x;
}

const BADGE_COLORS = { y: '#ffd257', o: '#e0a63a', d: '#b8862c', w: '#fff6cf', r: '#e4573d', b: '#5aa9e6', g: '#6cc070', s: '#c9cbd8', k: '#2b2236' };
const BADGE_ART = {
  first: ['....y....', '....y....', '...yyy...', 'yyyywyyyy', '.yyywyyy.', '..yyyyy..', '..yyoyy..', '.yyo.oyy.', '.yo...oy.'],
  ten: ['.rr...bb.', '..rr.bb..', '...rrb...', '..yyyyy..', '.ywyyyoy.', '.yywyyoy.', '.yyyyooy.', '..yyooy..', '...ooo...'],
  hundred: ['yyyyyyyyy', 'y.ywyyo.y', 'y.ywyyo.y', '.yywyyoy.', '...yyo...', '....y....', '....o....', '..ddddd..', '.ddddddd.'],
  night: ['...yyy...', '.yyo...w.', '.yo......', 'yyo...w..', 'yyo......', 'yyyo...o.', '.yyyooyy.', '..yyyyy..', '...ooo...'],
  early: ['....y....', '.y..y..y.', '..y...y..', '...ooo...', 'y.oyyyo.y', '..oyyyo..', '.oyywyyo.', 'rrrrrrrrr', '.rrrrrrr.'],
  crowd: ['....y....', '...yyy...', '.g..y..b.', 'ggg.y.bbb', '.g.yyy.b.', 'ggyyyyybb', 'ggyyyyybb', 'gg.yyy.bb', 'gg.yyy.bb'],
  robots: ['....r....', '....s....', '.sssssss.', '.sbbsbbs.', 'ssbwsbwss', '.sssssss.', '.srrrrrs.', '.sssssss.', '..s...s..'],
  marathon: ['ddddddddd', '.swwwwws.', '.syyyyys.', '..syyys..', '...sys...', '..swyws..', '.swwywws.', '.syyyyys.', 'ddddddddd'],
  busyDay: ['....yyyy.', '...yyyy..', '..yyyy...', '.yyyyyyy.', '....yyy..', '...yyy...', '..yyy....', '.yy......', '.y.......'],
  regular: ['.rr...rr.', 'rrrr.rrrr', 'rwrrrrrrr', 'rwrrrrrrr', 'rrrrrrrrr', '.rrrrrrr.', '..rrrrr..', '...rrr...', '....r....'],
};
/** `blank`: henüz kazanılmamış rozetin tek renk gölgesi. */
function badgeArt(c, id, x, y, size = 1, blank = null) {
  BADGE_ART[id]?.forEach((row, r) => [...row].forEach((k, i) => { if (k !== '.') rect(c, blank || BADGE_COLORS[k], x + i * size, y + r * size, size, size); }));
}
const isEarned = (badge) => badge.value >= badge.goal;

// ---------------------------------------------------------------- duvardakiler

let recordArt = {};
/** Sayılar değişene kadar bir kez çizilir. */
const once = (name, draw) => () => (recordArt[name] ||= draw());

/** En çok süren üç işin rengi; duvarda ve panelde aynı. */
const JOB_COLORS = ['#f2a93b', '#4d9fe0', '#5cb87a'];

/** Duvardaki ekran: bugün biten iş sayısı ve en çok süren üç işin süresi. İsimler tıklayınca açılan panelde. */
const liveBoardFlat = once('board', () => flat(62, 36, (c) => {
  const { done, jobs } = records.data, most = Math.max(1, ...jobs.map((job) => job.minutes));
  rect(c, '#4a4560', 0, 0, 62, 36); rect(c, '#2b2740', 2, 2, 58, 32);
  const x = pixelText(c, '#8ff3a8', String(done), 6, 7, 2) + 3;
  if (done < 100) pixelText(c, '#fff6e0', 'BİTTİ', x, 7, 2); else pixelText(c, '#fff6e0', 'BİTTİ', x, 12, 1);
  JOB_COLORS.forEach((color, i) => {
    rect(c, '#443f5e', 6, 20 + i * 4, 50, 3);
    if (jobs[i]) rect(c, color, 6, 20 + i * 4, Math.max(2, Math.round(50 * jobs[i].minutes / most)), 3);
  });
}));

const shelfFlat = once('shelf', () => flat(60, 32, (c) => {
  rect(c, '#8a5a3a', 0, 0, 60, 32); rect(c, '#5d4030', 2, 2, 56, 28);
  [13, 28].forEach((y) => { rect(c, '#b57d50', 0, y, 60, 2); rect(c, '#6f4833', 0, y + 2, 60, 1); });
  records.data.badges.forEach((badge, i) => badgeArt(c, badge.id, 3 + (i % 5) * 11, i < 5 ? 4 : 19, 1, isEarned(badge) ? null : '#7a5945'));
}));

// ---------------------------------------------------------------- panel

(() => {
  const node = (id) => document.getElementById(id);
  const make = (tag, className, text) => { const n = document.createElement(tag); if (className) n.className = className; if (text !== undefined) n.textContent = text; return n; };
  const duration = (minutes) => (minutes < 60 ? `${minutes} dk` : `${Math.floor(minutes / 60)} sa${minutes % 60 ? ` ${minutes % 60} dk` : ''}`);
  const button = node('today');
  let open = false;

  function badgeTile(badge) {
    const earned = isEarned(badge), tile = make('div', earned ? 'badge' : 'badge blank'), icon = canvasOf(36, 36), text = make('div', 'text');
    badgeArt(icon.getContext('2d'), badge.id, 0, 0, 4, earned ? null : '#cfc4ae');
    text.append(make('div', 'title', badge.name), make('div', 'sub', badge.text));
    if (!earned && badge.goal > 1) text.append(make('div', 'sub', `${badge.value} / ${badge.goal}`));
    tile.append(icon, text);
    return tile;
  }

  function render() {
    node('records').hidden = !open;
    if (!open) return;
    const { done, minutes, jobs, badges } = records.data, most = Math.max(1, ...jobs.map((job) => job.minutes));
    const head = make('div', 'head'), close = make('button', '', '×'), body = make('div', 'rows'), grid = make('div', 'badges');
    close.setAttribute('aria-label', 'Paneli gizle');
    close.onclick = () => records.toggle(false);
    head.append(make('b', '', 'Bugün'), close);
    body.append(make('div', 'sum', done || minutes ? `${done} iş bitti, ${duration(minutes)} çalışıldı` : 'Henüz bir dakikayı dolduran iş yok.'));
    body.append(...jobs.map((job, i) => {
      const row = make('div', 'job'), bar = make('div', 'bar');
      bar.style.width = `${Math.max(1, 100 * job.minutes / most)}%`;
      bar.style.background = JOB_COLORS[i] || '#b9b6c6';
      row.append(make('div', 'title', job.title || job.badge), make('div', 'time', duration(job.minutes)), bar);
      return row;
    }));
    grid.append(...badges.map(badgeTile));
    body.append(make('b', 'part', `Rozetler (${badges.filter(isEarned).length}/${badges.length})`), grid);
    const scroll = node('records').querySelector('.rows')?.scrollTop || 0;
    node('records').replaceChildren(head, body, make('div', 'foot', 'Yalnızca ofis açıkken sayılır.'));
    body.scrollTop = scroll;
  }

  records.toggle = (on = !open) => {
    if (on) { people.toggleList(false); shop.toggle(false); people.hideMenu(); button.classList.remove('fresh'); }
    open = on;
    button.setAttribute('aria-pressed', on);
    render();
  };

  /** Uygulama sayılar değişince çağırır; `fresh` yeni kazanılan rozetlerin kimlikleri. */
  records.update = (data, fresh = []) => {
    records.data = data;
    recordArt = {};
    backgroundKey = '';
    const names = data.badges.filter((badge) => fresh.includes(badge.id)).map((badge) => badge.name);
    if (names.length) {
      people.say(`${names.length > 1 ? 'Yeni rozetler' : 'Yeni rozet'}: ${names.join(', ')}`);
      sound.play('badge');
      button.classList.toggle('fresh', !open);
    }
    render();
  };

  button.append(iconCanvas('trophy'));
  button.addEventListener('click', () => records.toggle());
  window.addEventListener('keydown', (e) => { if (e.key === 'Escape' && open && !shop.on && !people.menuOpen()) records.toggle(false); });
})();
