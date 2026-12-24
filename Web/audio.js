// Sesler. Klavye gerçek kayıt (`keysounds.js`), ötekiler kodla üretilir. Varsayılan kapalı.
const sound = (() => {
  let context = null, keys = null, loading = null;
  const hands = new Map();
  const api = { on: false };

  function tone(frequency, start, length, volume, type = 'sine') {
    const osc = context.createOscillator(), gain = context.createGain();
    osc.type = type;
    osc.frequency.value = frequency;
    gain.gain.setValueAtTime(0, start);
    gain.gain.linearRampToValueAtTime(volume, start + 0.01);
    gain.gain.exponentialRampToValueAtTime(0.0001, start + length);
    osc.connect(gain).connect(context.destination);
    osc.start(start);
    osc.stop(start + length);
  }

  /** Metal paranın tek çarpması. Tınıları birbirinin katı olmadığı için nota gibi değil, şıngırtı gibi duyulur. */
  function clink(start, pitch, volume) {
    for (const [frequency, length, power] of [[3150, 0.1, 0.5], [4870, 0.22, 1], [7310, 0.16, 0.7], [10240, 0.08, 0.4]]) {
      const osc = context.createOscillator(), gain = context.createGain();
      osc.frequency.value = frequency * pitch;
      gain.gain.setValueAtTime(0, start);
      gain.gain.linearRampToValueAtTime(volume * power, start + 0.001);
      gain.gain.exponentialRampToValueAtTime(0.0001, start + length);
      osc.connect(gain).connect(context.destination);
      osc.start(start);
      osc.stop(start + length);
    }
  }

  /** Gömülü klavye kayıtlarını bir kez açar. */
  async function load() {
    const decode = (text) => context.decodeAudioData(Uint8Array.from(atob(text), (ch) => ch.charCodeAt(0)).buffer);
    const loaded = {};
    for (const [key, { down, up }] of Object.entries(KEY_SOUNDS)) loaded[key] = { down: await Promise.all(down.map(decode)), up: await decode(up) };
    keys = loaded;
  }

  function sit() {
    const gain = context.createGain(), pan = context.createStereoPanner();
    gain.connect(pan).connect(context.destination);
    return { gain, pan, stroke: typist(), pitch: 0.97 + Math.random() * 0.06, next: context.currentTime + Math.random() * 1.5, writing: false, last: -1 };
  }

  function hit(hand, buffer, start, force) {
    const source = context.createBufferSource(), gain = context.createGain();
    source.buffer = buffer;
    source.playbackRate.value = hand.pitch;
    gain.gain.value = force;
    source.connect(gain).connect(hand.gain);
    source.start(start);
  }

  api.enable = (on) => {
    api.on = on;
    if (on) { context ||= new AudioContext(); loading ||= load().catch((error) => console.error('Klavye kaydı açılamadı', error)); context.resume(); } else context?.suspend();
  };
  api.play = (name) => {
    if (!api.on) return;
    const t = context.currentTime;
    if (name === 'done') { tone(880, t, 0.5, 0.12); tone(1318, t + 0.09, 0.7, 0.1); }
    if (name === 'coin') { clink(t, 1, 0.05); clink(t + 0.075, 1.09, 0.032); clink(t + 0.125, 0.95, 0.018); }
    if (name === 'stuck') { tone(330, t, 0.25, 0.12, 'triangle'); tone(247, t + 0.22, 0.5, 0.12, 'triangle'); }
    if (name === 'badge') [784, 988, 1175, 1568].forEach((f, i) => tone(f, t + i * 0.1, i === 3 ? 0.7 : 0.16, 0.09, 'triangle'));
    if (name === 'waiting') { tone(587, t, 0.16, 0.12, 'triangle'); tone(784, t + 0.16, 0.16, 0.12, 'triangle'); tone(988, t + 0.32, 0.4, 0.12, 'triangle'); }
  };
  /**
   * Her karede çağrılır; önündeki çeyrek saniyenin vuruşlarını sıraya koyar.
   * `typists`: yazanlar. `side`: -1 sol, 1 sağ. `near`: 0 uzak, 1 yakın. `robot`: daha hafif basar.
   */
  api.typing = (typists) => {
    if (!api.on || !keys) return;
    const now = context.currentTime;
    for (const [id, hand] of hands) if (!typists.some((t) => t.id === id)) { hand.gain.gain.setTargetAtTime(0, now, 0.05); hands.delete(id); }
    for (const { id, side, near, robot } of typists) {
      if (!hands.has(id)) hands.set(id, sit());
      const hand = hands.get(id);
      hand.pan.pan.value = side * 0.6;
      hand.gain.gain.value = (0.45 + near * 0.45) * (robot ? 0.6 : 1);
      if (hand.next < now - 0.3) hand.next = now + Math.random(); // pencere bir süre gizliydi
      while (hand.next < now + 0.25) {
        // Satıra başlayan sıra bekler: kalabalıkta da aynı anda en fazla iki klavye duyulur.
        if (!hand.writing && [...hands.values()].filter((h) => h.writing).length >= 2) { hand.next = now + 0.5 + Math.random() * 1.5; break; }
        const { key, wait, force, hold } = hand.stroke();
        hand.writing = key !== 'enter';
        hand.next += wait;
        const { down, up } = keys[key], power = key === 'erase' ? force * 0.6 : force; // silme tuşunun kaydı ötekilerden gür
        let n = Math.floor(Math.random() * down.length);
        if (n === hand.last) n = (n + 1) % down.length;
        hand.last = n;
        const at = Math.max(now, hand.next);
        hit(hand, down[n], at, power);
        hit(hand, up, at + hold, power);
      }
    }
  };
  return api;
})();
