// Kadro: kim kadın, kim erkek. Yeni gelen az olan tarafa katılır, sonra hep aynı kişi kalır. Ofis düzeniyle birlikte saklanır.
const staff = (() => {
  const MOST = 300;
  const busy = (agent) => agent.state !== 'idle';
  /** Artı: kadınlar fazla, eksi: erkekler fazla. */
  const lead = (list) => list.reduce((sum, { id }) => sum + ({ true: 1, false: -1 }[design.staff[id]] || 0), 0);

  function hire(agents) {
    const people = agents.filter((a) => !a.parentId), known = design.staff;
    // Çalışanlar önce yerleşir ki ekrandaki ekip de dengeli olsun.
    const fresh = people.filter((a) => !(a.id in known)).sort((a, b) => busy(b) - busy(a));
    if (!fresh.length) return;
    for (const { id } of fresh) {
      const more = lead(people) || lead(people.filter(busy));
      known[id] = more ? more < 0 : lookOf(id).woman;
    }
    const present = new Set(people.map((a) => a.id)), gone = Object.keys(known).filter((id) => !present.has(id));
    for (const id of gone.slice(0, Math.max(0, gone.length + present.size - MOST))) delete known[id];
    saveDesign();
  }

  return { hire, look: (id) => lookOf(id, design.staff[id]) };
})();
