// Oturumları yönetmek: sağ tık menüsü, açık oturumlar listesi, kapatma ve kısa mesajlar.
const people = {};

(() => {
  const node = (id) => document.getElementById(id);
  const make = (tag, className, text) => { const n = document.createElement(tag); if (className) n.className = className; if (text !== undefined) n.textContent = text; return n; };
  const button = (text, run, className = '') => { const b = make('button', className, text); b.onclick = run; return b; };
  const LONG_IDLE = 60 * 60000;
  const owners = () => agents.filter((a) => !a.parentId);
  const nameOf = (id) => agents.find((a) => a.id === id)?.badge || names.get(id) || 'Oturum';
  const names = new Map(); // kapananın adı mesajda da lazım
  const closing = new Set();
  let listOpen = false, listKey = '', confirming = null, toastTimer = 0;

  // ------------------------------------------------------------- mesaj

  people.say = (text) => {
    node('toast').textContent = text;
    node('toast').hidden = false;
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => { node('toast').hidden = true; }, 6000);
  };

  // ------------------------------------------------------------- kapatma

  /** Boştakini kapatmak kayıpsızdır; diğerlerinde ne kaybedileceği önce söylenir. */
  function warning(agent) {
    const robots = agents.filter((a) => a.parentId === agent.id).length;
    const also = robots ? ` ${robots} robotu da durur.` : '';
    if (agent.state === 'working') return `${agent.stuckSince ? 'Takılmış görünüyor' : 'Şu an çalışıyor'}, işi yarım kalır.${also}`;
    if (agent.state === 'waiting') return `Senden cevap bekliyor, sorusu yanıtsız kalır.${also}`;
    if (agent.state === 'background') return `Arka plandaki işi de durur.${also}`;
    return '';
  }

  function close(ids, evenIfBusy) {
    ids.forEach((id) => { closing.add(id); names.set(id, nameOf(id)); });
    host.send({ type: 'close', ids, evenIfBusy });
    people.say(ids.length === 1 ? `${nameOf(ids[0])} kapatılıyor` : `${ids.length} oturum kapatılıyor`);
    people.hideMenu();
    confirming = null;
    renderList(true);
  }

  /** Uygulama sonucu bildirir: { kimlik: closed | gone | busy | failed } */
  people.closed = (report) => {
    const pick = (...kinds) => Object.keys(report).filter((id) => kinds.includes(report[id]));
    const done = pick('closed', 'gone'), busy = pick('busy'), failed = pick('failed');
    const list = (ids) => ids.map(nameOf).join(', ');
    const parts = [];
    if (done.length) parts.push(`${done.length === 1 ? list(done) : done.length + ' oturum'} kapandı, sohbeti duruyor.`);
    if (busy.length) parts.push(`${list(busy)} o sırada çalışmaya başladı, kapatmadım.`);
    if (failed.length) parts.push(`${list(failed)} kapanmadı, Claude uygulamasından kapatabilirsin.`);
    Object.keys(report).forEach((id) => closing.delete(id));
    people.say(parts.join(' '));
    renderList(true);
  };

  // ------------------------------------------------------------- sağ tık menüsü

  people.hideMenu = () => { node('menu').hidden = true; };
  people.menuOpen = () => !node('menu').hidden;

  people.showMenu = (id, x, y, sure = false) => {
    const agent = agents.find((a) => a.id === id), menu = node('menu');
    if (!agent) return;
    const items = [make('b', '', agent.badge)];
    if (agent.parentId) {
      items.push(make('p', '', !host.canClose ? statusText(agent) : `Robot tek başına durdurulamıyor. Sahibi ${nameOf(agent.parentId)} kapanınca o da durur.`));
      if (host.canClose) items.push(button('Sahibini kapat', () => people.showMenu(agent.parentId, x, y, true)));
    } else if (closing.has(id)) {
      items.push(make('p', '', 'Kapatılıyor'));
    } else if (sure && warning(agent)) {
      items.push(make('p', '', warning(agent)), button('Yine de kapat', () => close([id], true), 'danger'), button('Vazgeç', people.hideMenu));
    } else {
      items.push(make('p', '', statusText(agent)));
      if (agent.openId) items.push(button('Sohbeti aç', () => { people.hideMenu(); host.send({ type: 'open', id: agent.openId }); }));
      if (host.canClose) items.push(button('Oturumu kapat', () => (warning(agent) ? people.showMenu(id, x, y, true) : close([id], false))));
    }
    menu.replaceChildren(...items);
    menu.hidden = false;
    card.hidden = true;
    menu.style.left = Math.max(8, Math.min(x, innerWidth - menu.offsetWidth - 8)) + 'px';
    menu.style.top = Math.max(8, Math.min(y, innerHeight - menu.offsetHeight - 8)) + 'px';
    menu.querySelector('button')?.focus({ preventScroll: true });
  };

  // ------------------------------------------------------------- açık oturumlar listesi

  people.toggleList = (on = !listOpen) => {
    listOpen = on;
    confirming = null;
    if (on) { shop.toggle(false); records.toggle(false); people.hideMenu(); }
    node('list').hidden = !on;
    renderList(true);
  };

  function renderList(force = false) {
    if (!listOpen) return;
    // En uzun süredir boşta olan en üstte.
    const rows = owners().sort((a, b) => (b.state === 'idle') - (a.state === 'idle') || a.since - b.since);
    const old = rows.filter((a) => a.state === 'idle' && Date.now() - a.since > LONG_IDLE && !closing.has(a.id));
    // Aynı içerik yeniden çizilmez ki tıklama ve kaydırma bozulmasın.
    const key = JSON.stringify([confirming, [...closing], old.length, rows.map((a) => [a.id, a.title, a.state, statusText(a)])]);
    if (!force && key === listKey) return;
    listKey = key;

    const head = make('div', 'head');
    head.append(make('b', '', `Açık oturumlar (${rows.length})`), button('×', () => people.toggleList(false)));
    head.lastChild.setAttribute('aria-label', 'Listeyi gizle');
    const bulk = make('div', 'bulk');
    if (rows.some((a) => a.state === 'waiting')) bulk.append(button(`En uzun bekleyene git (${host.jumpKey})`, () => host.send({ type: 'jump' })));
    if (confirming === 'old' && old.length) {
      bulk.append(make('span', '', `${old.length} oturum kapansın mı?`), button('Kapat', () => close(old.map((a) => a.id), false), 'danger'), button('Vazgeç', () => { confirming = null; renderList(true); }));
    } else if (old.length && host.canClose) {
      bulk.append(button(`1 saatten uzun boşta olan ${old.length} oturumu kapat`, () => { confirming = 'old'; renderList(true); }));
    }
    const body = make('div', 'rows');
    body.append(...rows.map((agent) => {
      const row = make('div', 'row'), text = make('div', 'text');
      row.style.setProperty('--dot', STATE_COLORS[moodOf(agent)]);
      text.append(make('div', 'title', agent.title || agent.badge));
      if (confirming === agent.id) {
        text.append(make('div', 'sub', warning(agent) || 'Kapansın mı?'));
        row.append(text, button('Yine de kapat', () => close([agent.id], true), 'danger'), button('Vazgeç', () => { confirming = null; renderList(true); }));
        return row;
      }
      text.append(make('div', 'sub', closing.has(agent.id) ? 'kapatılıyor' : `${statusText(agent)} · ${agent.folder}`));
      row.append(text);
      if (closing.has(agent.id)) return row;
      if (agent.openId) row.append(button('Aç', () => host.send({ type: 'open', id: agent.openId })));
      if (host.canClose) row.append(button('Kapat', () => { if (warning(agent)) { confirming = agent.id; renderList(true); } else close([agent.id], false); }));
      return row;
    }));
    const scroll = node('list').querySelector('.rows')?.scrollTop || 0;
    node('list').replaceChildren(head, bulk, body);
    if (host.canClose) node('list').append(make('div', 'foot', 'Kapatmak sohbeti silmez. Claude uygulamasında yazınca kaldığı yerden devam eder.'));
    body.scrollTop = scroll;
  }

  people.refresh = () => {
    for (const id of closing) if (!agents.some((a) => a.id === id)) closing.delete(id);
    renderList();
  };

  window.addEventListener('pointerdown', (e) => { if (people.menuOpen() && !node('menu').contains(e.target)) people.hideMenu(); }, true);
  window.addEventListener('blur', people.hideMenu);
  window.addEventListener('keydown', (e) => {
    if (e.key !== 'Escape' || shop.on) return;
    if (people.menuOpen()) people.hideMenu(); else if (listOpen) people.toggleList(false);
  });
})();
