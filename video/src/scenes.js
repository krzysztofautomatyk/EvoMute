// Every frame is a pure function of the time, so a render can be repeated.
const BLUE = '#2a68e6', VIOLET = '#6c3ee0', PANEL = '#1d2030', MUTED = '#9aa0b8', GREEN = '#4ade80', RED = '#f87171';
let T;

const clamp = v => Math.max(0, Math.min(1, v));
const ease = v => 1 - Math.pow(1 - clamp(v), 3);
const inside = (t, range) => t >= range[0] && t < range[1];
const esc = s => s.replace(/&/g, '&amp;').replace(/</g, '&lt;');

const rect = (x, y, w, h, fill, r = 0, extra = '') => `<rect x="${x}" y="${y}" width="${w}" height="${h}" rx="${r}" fill="${fill}" ${extra}/>`;
const label = (x, y, s, size, extra = '') => `<text x="${x}" y="${y}" font-size="${size}" ${extra}>${esc(s)}</text>`;
const centre = (x, y, s, size, extra = '') => label(x, y, s, size, `text-anchor="middle" ${extra}`);
const group = (opacity, dy, body) => `<g opacity="${clamp(opacity)}" transform="translate(0 ${dy})">${body}</g>`;
const logo = (x, y, size) => `<image href="../../assets/logo/evomute.svg" x="${x}" y="${y}" width="${size}" height="${size}"/>`;

// Ania: headphones, a separate microphone, a mouth that moves only while speaking.
function ania(t, talking, worried) {
  const mouth = talking ? 8 + 14 * Math.abs(Math.sin(t * 14)) : 4;
  const bob = Math.sin(t * 2.2) * 3;
  return `<g transform="translate(0 ${bob})">
    <path d="M250 900 q0 -230 190 -230 q190 0 190 230 z" fill="${VIOLET}"/>
    <circle cx="440" cy="530" r="125" fill="#f2c6a0"/>
    <path d="M310 540 q-20 -180 130 -180 q150 0 130 180 q-20 -90 -60 -100 q-70 40 -200 10 z" fill="#4a2f27"/>
    <path d="M305 540 q0 -175 135 -175 q135 0 135 175" fill="none" stroke="#e8eaf6" stroke-width="20"/>
    ${rect(280, 510, 50, 100, '#e8eaf6', 22)}${rect(550, 510, 50, 100, '#e8eaf6', 22)}
    <circle cx="398" cy="535" r="11" fill="#222"/><circle cx="482" cy="535" r="11" fill="#222"/>
    ${worried ? '<path d="M375 505 l45 -14 M505 505 l-45 -14" stroke="#4a2f27" stroke-width="8"/>' : ''}
    <ellipse cx="440" cy="598" rx="24" ry="${mouth}" fill="#8a3b3b"/>
  </g>
  ${rect(140, 880, 700, 26, '#3a3f57', 8)}
  <path d="M720 880 v-130" stroke="#8b90a8" stroke-width="12"/>${rect(694, 670, 52, 100, '#c7cbe0', 26)}`;
}

function notes(t, level) {
  return [0, 1, 2, 3].map(i => {
    const p = (t * 0.45 + i / 4) % 1;
    const x = i % 2 ? 610 + p * 120 : 265 - p * 120;
    return `<text x="${x}" y="${560 - p * 210}" font-size="${30 + 36 * level}" fill="${BLUE}" opacity="${level * (1 - p)}">♪</text>`;
  }).join('');
}

function volume(t, level) {
  const bars = Array.from({ length: 22 }, (_, i) => {
    const h = 6 + level * (20 + 46 * Math.abs(Math.sin(t * 5.3 + i * 1.7) * Math.sin(t * 2.1 + i)));
    return rect(1360 + i * 21, 172 - h / 2, 12, h, level > 0.05 ? GREEN : RED, 5);
  }).join('');
  const state = level > 0.05 ? `${Math.round(level * 100)}%` : '0% ✕';
  return rect(1330, 60, 530, 190, PANEL, 24)
    + label(1360, 108, T.text.ui.music, 30, `fill="${MUTED}"`)
    + label(1830, 108, state, 32, `font-weight="700" text-anchor="end" fill="${level > 0.05 ? GREEN : RED}"`)
    + bars + rect(1360, 218, 470, 10, '#33374d', 5) + rect(1360, 218, 470 * level, 10, level > 0.05 ? GREEN : RED, 5);
}

// The player keeps running while muted: the app never pauses it.
function player(t, paused, position) {
  const icon = paused
    ? '<path d="M1003 186 l34 22 l-34 22 z" fill="#fff"/>'
    : rect(1003, 186, 11, 44, '#fff') + rect(1024, 186, 11, 44, '#fff');
  return rect(940, 150, 340, 116, PANEL, 20) + `<circle cx="1020" cy="208" r="40" fill="${BLUE}"/>` + icon
    + rect(1080, 203, 170, 10, '#33374d', 5) + rect(1080, 203, 40 + (position % 40) * 3, 10, '#e8eaf6', 5)
    + label(940, 130, T.text.ui.player, 26, `fill="${MUTED}"`);
}

function mail(words, listening) {
  const lines = [];
  for (const word of words.split(' ')) {
    if (lines.length && (lines[lines.length - 1] + ' ' + word).length <= 30) lines[lines.length - 1] += ' ' + word;
    else lines.push(word);
  }
  return rect(940, 320, 860, 460, '#f7f8fc', 24) + rect(940, 320, 860, 80, '#e3e6f3', 24)
    + label(980, 373, T.text.ui.mail, 34, 'font-weight="700" fill="#1d2030"')
    + label(980, 456, T.text.ui.to, 32, 'fill="#5b6079"')
    + rect(980, 480, 780, 3, '#d5d9ea')
    + lines.map((l, i) => label(980, 550 + i * 60, l, 42, 'fill="#1d2030"')).join('')
    + `<circle cx="1005" cy="728" r="16" fill="${listening ? RED : '#b9bed2'}"/>`
    + label(1040, 739, T.text.ui.mic, 30, 'fill="#5b6079"');
}

// Words appear as they are spoken.
function typed(t, range, sentence) {
  const words = sentence.split(' ');
  const count = Math.ceil(clamp((t - range[0]) / (range[1] - range[0])) * words.length);
  return words.slice(0, count).join(' ');
}

const caption = (s, t, from, size = 68) => s ? group(ease((t - from) / 0.35), 24 * (1 - ease((t - from) / 0.35)),
  rect(960 - Math.min(880, s.length * size * 0.31), 926, Math.min(1760, s.length * size * 0.62), 108, '#000000cc', 24)
  + centre(960, 1003 - (68 - size) / 3, s, size, 'font-weight="700"')) : '';

function office(t, name, level) {
  const e = T.events, c = T.text.captions, s = T.scenes[name];
  const talking = ['try1', 'try2', 'demo'].some(k => inside(t, e[k]));
  const paused = e.off.some(r => inside(t, r));
  let words = '', listening = false, extra = '', text = '', from = s[0], worried = false, size = 68;
  if (name === 'dictate') {
    words = typed(t, e.try1, T.text.ania.try1);
    if (t >= e.try2[0]) words = words.replace('…', '') + ' ' + typed(t, e.try2, T.text.ania.try2.replace('…', ''));
    listening = t >= e.try1[0];
    if (t >= e.try1[1] - 0.3) { text = c.dictate; from = e.try1[1] - 0.3; worried = true; }
  }
  if (name === 'montage') {
    const n = e.clicks.filter(x => x <= t).length;
    worried = true;
    words = T.text.ania.try1.replace('…', '') + ' ' + T.text.ania.try2.replace('…', '');
    text = c.montage;
    extra = rect(140, 150, 300, 150, PANEL, 24) + label(170, 200, T.text.ui.clicks, 30, `fill="${MUTED}"`)
      + label(170, 275, String(n), 70, `font-weight="700" fill="${RED}"`);
  }
  if (name === 'demo') {
    words = typed(t, e.demo, T.text.ania.demo);
    listening = inside(t, e.mute);
    if (inside(t, e.mute)) { text = c.demoTalk; from = e.mute[0]; }
    if (t >= e.mute[1]) { text = c.demoStop; from = e.mute[1]; }
    extra = rect(140, 150, 300, 120, PANEL, 24) + logo(165, 172, 76) + label(260, 222, 'EvoMute', 34, 'font-weight="700"');
  }
  if (name === 'intro') words = '';
  return ania(t, talking, worried) + notes(t, level) + player(t, paused, t) + mail(words, listening)
    + volume(t, level) + extra + caption(text, t, from, size);
}

const scenes = {
  intro: (t, level) => office(t, 'intro', level),
  dictate: (t, level) => office(t, 'dictate', level),
  montage: (t, level) => office(t, 'montage', level),
  demo: (t, level) => office(t, 'demo', level),
  reveal(t) {
    const p = ease((t - T.scenes.reveal[0]) / 0.7);
    return group(p, 40 * (1 - p), logo(780, 190, 360) + centre(960, 690, 'EvoMute', 130, 'font-weight="700"')
      + centre(960, 780, T.text.narration.reveal.replace(/Iwo Mjut|Evo Mute/, 'EvoMute'), 44, `fill="${MUTED}"`));
  },
  modes(t) {
    const from = T.scenes.modes[0];
    const tiles = T.text.ui.tiles.map(([title, detail], i) => {
      const p = ease((t - from - 0.6 - i * 0.9) / 0.5);
      const x = 120 + i * 580;
      const fill = [0, 0.3, 1][i];
      const bars = [0, 1, 2].map(j => {
        const level = i === 2 ? (j === 1 ? 0 : 1) : fill;
        return rect(x + 140 + j * 80, 620 - 20 - 170 * level, 44, 20 + 170 * level, level ? GREEN : RED, 10);
      }).join('');
      return group(p, 60 * (1 - p), rect(x, 320, 520, 470, PANEL, 32) + bars
        + centre(x + 260, 700, title, 42, 'font-weight="700"') + centre(x + 260, 752, detail, 30, `fill="${MUTED}"`));
    }).join('');
    return centre(960, 200, T.text.captions.modes, 80, 'font-weight="700"') + tiles;
  },
  privacy(t) {
    const from = T.scenes.privacy[0];
    const wave = Array.from({ length: 17 }, (_, i) => {
      const h = 24 + 140 * Math.abs(Math.sin(t * 6 + i * 0.9)) * Math.sin((i + 1) / 18 * Math.PI);
      return rect(712 + i * 30, 430 - h / 2, 16, h, BLUE, 8);
    }).join('');
    const chips = T.text.ui.privacy.map((s, i) => group(ease((t - from - 2 - i * 0.7) / 0.5), 0,
      rect(190 + i * 540, 760, 460, 100, PANEL, 50) + centre(420 + i * 540, 824, '✕  ' + s, 38))).join('');
    return `<rect x="610" y="220" width="700" height="420" rx="28" fill="none" stroke="#e8eaf6" stroke-width="16"/>`
      + rect(520, 660, 880, 26, '#e8eaf6', 12) + wave + chips + caption(T.text.captions.privacy, t, from + 0.3, 56);
  },
  end(t) {
    const p = ease((t - T.scenes.end[0]) / 0.6);
    return group(p, 30 * (1 - p), logo(830, 110, 260) + centre(960, 500, 'EvoMute', 120, 'font-weight="700"')
      + centre(960, 590, T.text.ui.tagline, 52) + centre(960, 690, T.text.ui.free, 36, `fill="${MUTED}"`)
      + centre(960, 790, 'github.com/krzysztofautomatyk/EvoMute', 40, `fill="#8fb4ff"`)
      + centre(960, 920, T.text.captions.end, 38, `fill="#ffd27a"`));
  }
};

window.render = frame => {
  T = window.TIMELINE;
  const t = frame / T.fps;
  const level = T.level[Math.min(frame, T.level.length - 1)];
  const name = Object.keys(T.scenes).find(k => inside(t, T.scenes[k])) || 'end';
  document.getElementById('stage').innerHTML = rect(0, 0, 1920, 1080, '#12141f') + scenes[name](t, level)
    + label(40, 1055, T.text.ui.note, 24, `fill="${MUTED}"`);
};
