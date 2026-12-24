// İnsanın yazma ritmi. Ses çalmaz; `audio.js` çalar.
const bell = (random) => Math.sqrt(-2 * Math.log(1 - random())) * Math.cos(2 * Math.PI * random());

/**
 * Yazan bir kişi. Her çağrı bir sonraki vuruşu verir: hangi tuş, kaç saniye sonra, ne kadar güçlü, kaç saniye basılı.
 * Kelime kelime yazar, arada yanlışını siler, satır bitince durup düşünür.
 */
function typist(random = Math.random) {
  const pace = 0.21 + random() * 0.09;
  const between = (a, b) => a + random() * (b - a);
  let letters = Math.round(between(2, 8)), words = Math.round(between(2, 6)), erase = 0, retype = 0, rest = 0;
  return () => {
    let key = 'letter', wait = pace * Math.exp(bell(random) * 0.26) + rest;
    rest = 0;
    if (erase) {
      key = 'erase'; wait = pace * between(0.95, 1.1);
      if (!--erase) { letters = retype; rest = between(0.05, 0.2); }
    } else if (letters > 0) {
      letters--;
      if (!letters && random() < 0.06) { erase = retype = Math.round(between(2, 4)); rest = between(0.15, 0.4); }
    } else if (words > 0) {
      key = 'space'; words--;
      letters = Math.round(between(2, 8));
      rest = random() < 0.2 ? between(0.6, 1.8) : between(0.05, 0.25);
    } else {
      key = 'enter'; wait += between(0.05, 0.2);
      letters = Math.round(between(2, 8)); words = Math.round(between(2, 6));
      rest = between(2, 6);
    }
    return { key, wait, force: between(0.75, 1), hold: between(0.08, 0.13) };
  };
}
