// Sahte veri: index.html?mock=12&hour=22  (&live=1 ile durumlar kendiliğinden değişir, &coin=5000 ile cüzdan dolu gelir)
(() => {
  const query = new URLSearchParams(location.search);
  if (!query.has('mock')) return;
  const jobs = [
    ['working', 'code', 'kod yazıyor', 'App.cs'], ['waiting', 'think', 'onay bekliyor'], ['working', 'test', 'test ediyor'],
    ['idle', 'generic', 'boşta'], ['background', 'terminal', 'arka planda'], ['working', 'browser', 'tarayıcıda'],
    ['idle', 'generic', 'boşta'], ['working', 'chart', 'piyasaya bakıyor'], ['idle', 'generic', 'boşta'], ['working', 'board', "Jira'ya bakıyor"],
    ['idle', 'generic', 'boşta'], ['working', 'think', 'düşünüyor'], ['working', 'terminal', 'terminalde'], ['working', 'read', 'inceliyor'],
    ['working', 'build', 'derliyor'], ['working', 'web', "araştırıyor"], ['working', 'design', 'sayfa hazırlıyor'], ['working', 'delegate', 'iş dağıtıyor'],
  ];
  const count = Number(query.get('mock'));
  const make = (i, job = jobs[i % jobs.length]) => ({
    id: 'demo-' + i, parentId: null, role: 'session', title: `ABC-${100 + i} örnek iş başlığı`, badge: i % 3 ? `ABC-${100 + i}` : 'Docker build', folder: 'demo',
    state: job[0], activity: job[1], bubble: job[2], detail: job[3], step: job[0] === 'working' ? 'Testleri yaz ve çalıştır' : null,
    since: Date.now() - (i % 4 === 3 ? 4 : 200) * 60000, openId: 'local_demo',
  });
  const helper = (owner, n, role, bubble, activity) => ({ ...make(owner), id: `demo-${owner}/h${n}`, parentId: 'demo-' + owner, role, badge: role, title: 'bağımsız inceleme', state: 'working', bubble, activity, step: null });
  let list = Array.from({ length: count }, (_, i) => make(i));
  if (count > 2) list.push(helper(0, 1, 'reviewer', 'inceliyor', 'read'), helper(2, 1, 'tester', 'tarayıcıda', 'browser'), helper(2, 2, 'web-fetch', "araştırıyor", 'web'));
  window.office.restore('', Number(query.get('coin') || 0));
  window.office.update(list);
  // Uygulamada bu sayılar Records.swift'ten gelir.
  const goals = [['first', 'İlk iş', 'Bir iş bitti', 1, 1], ['ten', 'Onluk', '10 iş bitti', 10, 10], ['hundred', 'Yüzlük', '100 iş bitti', 42, 100], ['night', 'Gece kuşu', 'Gece 12 ile 5 arasında iş bitti', 1, 1],
    ['early', 'Erkenci', 'Sabah 5 ile 8 arasında iş bitti', 0, 1], ['crowd', 'Orkestra şefi', '5 oturum aynı anda çalıştı', 5, 5], ['robots', 'Robot ordusu', '5 robot aynı anda çalıştı', 3, 5],
    ['marathon', 'Maraton', 'Tek iş 60 dakika çalışarak bitti', 60, 60], ['busyDay', 'Bereketli gün', 'Bir günde 10 iş bitti', 7, 10], ['regular', 'Müdavim', '20 ayrı günde iş bitti', 12, 20]];
  const board = { done: 7, minutes: 251, jobs: [['ABC-102', 130], ['Docker build', 64], ['ABC-105', 38], ['ABC-111', 19]].map(([badge, minutes]) => ({ badge, title: badge + ' örnek iş başlığı', minutes })), badges: goals.map(([id, name, text, value, goal]) => ({ id, name, text, value, goal })) };
  window.office.records(board);
  window.mock = { board, sent: [], list: () => list, set: (next) => { list = next; window.office.update(list); }, make, helper, jobs };
  // Uygulama yokken kapatma: 0,8 saniye sonra oturum listeden düşer.
  host.send = (message) => {
    window.mock.sent.push(message);
    if (message.type !== 'close') return;
    setTimeout(() => {
      window.mock.set(list.filter((a) => !message.ids.includes(a.parentId || a.id)));
      window.office.closed(Object.fromEntries(message.ids.map((id) => [id, 'closed'])));
    }, 800);
  };
  if (query.has('live')) setInterval(() => {
    const i = Math.floor(Math.random() * count);
    window.mock.set(list.map((a) => a.id === 'demo-' + i ? { ...make(i, jobs[Math.floor(Math.random() * jobs.length)]), since: Date.now() } : a));
  }, 3000);
})();
