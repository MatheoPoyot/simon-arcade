// Utilitaires partagés par toutes les pages du site Simon Arcade

// Métadonnées des modes (mêmes titres et couleurs que GameModeInfo côté Unity)
const MODES = {
  ArcadeEvolution:  { title: 'Arcade Évolution', color: '#00e6ff', tag: 'Mode principal' },
  TurboBPM:         { title: 'Turbo Speed',      color: '#ffbf1a', tag: 'Vitesse max' },
  ContinuousRotate: { title: 'Tournis Non-Stop', color: '#d933ff', tag: 'Rotation continue' },
  ContinuousSwap:   { title: 'Swap Mania',       color: '#ff2666', tag: 'Permutation continue' },
  PureClassic:      { title: 'Pur Classique',    color: '#1aff80', tag: 'Mémoire pure' },
  ClassicDuo:       { title: 'Duo Classique',    color: '#ffe626', tag: '2 joueurs', noScore: true }
};

function modeTitle(id) {
  return (MODES[id] && MODES[id].title) || id || '—';
}

// Barre de navigation commune, injectée dans <nav id="nav">
function renderNav() {
  const nav = document.getElementById('nav');
  if (!nav) return;
  const page = location.pathname.replace(/\/$/, '/index').split('/').pop().replace('.html', '') || 'index';
  const links = [
    ['index', '/', 'Accueil'],
    ['lore', '/lore', 'Lore'],
    ['blog', '/blog', 'Blog'],
    ['leaderboard', '/leaderboard', 'Scores'],
    ['live', '/live', 'Live']
  ];
  nav.className = 'nav';
  nav.innerHTML = `
    <div class="wrap">
      <a class="logo" href="/"><span class="logo-wheel"></span>SIMON ARCADE</a>
      <ul>${links.map(([id, href, label]) =>
        `<li><a class="link${id === page ? ' active' : ''}${id === 'live' ? ' live' : ''}" href="${href}">${label}</a></li>`).join('')}
      </ul>
    </div>`;
}

function escapeHtml(s) {
  return String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
}

// Mini rendu Markdown pour le blog : titres, gras, italique, code, liens, images, listes, paragraphes
function renderMarkdown(md) {
  const inline = s => escapeHtml(s)
    .replace(/!\[([^\]]*)\]\(([^)\s]+)\)/g, '<img src="$2" alt="$1">')
    .replace(/\[([^\]]+)\]\(([^)\s]+)\)/g, '<a href="$2">$1</a>')
    .replace(/`([^`]+)`/g, '<code>$1</code>')
    .replace(/\*\*([^*]+)\*\*/g, '<strong>$1</strong>')
    .replace(/\*([^*]+)\*/g, '<em>$1</em>');

  const out = [];
  let list = null;
  let para = [];
  const flushPara = () => { if (para.length) { out.push(`<p>${inline(para.join(' '))}</p>`); para = []; } };
  const flushList = () => { if (list) { out.push(`<ul>${list.map(li => `<li>${inline(li)}</li>`).join('')}</ul>`); list = null; } };

  for (const line of md.split('\n')) {
    const h = line.match(/^(#{1,3})\s+(.*)/);
    const li = line.match(/^\s*[-*]\s+(.*)/);
    if (h) { flushPara(); flushList(); const lvl = Math.min(3, h[1].length + 1); out.push(`<h${lvl}>${inline(h[2])}</h${lvl}>`); }
    else if (li) { flushPara(); (list = list || []).push(li[1]); }
    else if (!line.trim()) { flushPara(); flushList(); }
    else { flushList(); para.push(line.trim()); }
  }
  flushPara(); flushList();
  return out.join('\n');
}

// Connexion WebSocket spectateur avec reconnexion automatique
function connectLive(onMessage, onStatus) {
  let ws;
  let retry = 1000;
  function open() {
    const proto = location.protocol === 'https:' ? 'wss' : 'ws';
    ws = new WebSocket(`${proto}://${location.host}/ws?role=viewer`);
    ws.onopen = () => { retry = 1000; onStatus && onStatus(true); };
    ws.onmessage = e => { try { onMessage(JSON.parse(e.data)); } catch { /* message ignoré */ } };
    ws.onclose = () => {
      onStatus && onStatus(false);
      setTimeout(open, retry);
      retry = Math.min(retry * 2, 10000);
    };
  }
  open();
  return { send: msg => ws && ws.readyState === WebSocket.OPEN && ws.send(JSON.stringify(msg)) };
}

// Poussière lumineuse en fond, comme dans le jeu (désactivée si l'utilisateur réduit les animations)
function startParticles() {
  if (matchMedia('(prefers-reduced-motion: reduce)').matches) return;
  const canvas = document.createElement('canvas');
  canvas.id = 'particles';
  document.body.prepend(canvas);
  const ctx = canvas.getContext('2d');
  const colors = ['0,230,255', '255,30,160', '90,140,255'];
  let w, h, dpr;
  const dots = [];

  function resize() {
    dpr = Math.min(window.devicePixelRatio || 1, 2);
    w = canvas.width = innerWidth * dpr;
    h = canvas.height = innerHeight * dpr;
    canvas.style.width = innerWidth + 'px';
    canvas.style.height = innerHeight + 'px';
  }
  resize();
  addEventListener('resize', resize);

  const count = Math.round(Math.min(60, innerWidth / 25));
  for (let i = 0; i < count; i++) {
    dots.push({
      x: Math.random() * w, y: Math.random() * h,
      vx: (Math.random() - 0.5) * 0.15, vy: -0.05 - Math.random() * 0.2,
      r: 0.6 + Math.random() * 1.6, c: colors[i % colors.length], p: Math.random() * Math.PI * 2
    });
  }

  function frame(t) {
    ctx.clearRect(0, 0, w, h);
    for (const d of dots) {
      d.x += d.vx * dpr; d.y += d.vy * dpr;
      if (d.y < -10) { d.y = h + 10; d.x = Math.random() * w; }
      if (d.x < -10) d.x = w + 10; else if (d.x > w + 10) d.x = -10;
      const a = 0.25 + 0.25 * Math.sin(t / 900 + d.p);
      const g = ctx.createRadialGradient(d.x, d.y, 0, d.x, d.y, d.r * 4 * dpr);
      g.addColorStop(0, `rgba(${d.c},${a})`);
      g.addColorStop(1, `rgba(${d.c},0)`);
      ctx.fillStyle = g;
      ctx.beginPath();
      ctx.arc(d.x, d.y, d.r * 4 * dpr, 0, Math.PI * 2);
      ctx.fill();
    }
    requestAnimationFrame(frame);
  }
  requestAnimationFrame(frame);
}

document.addEventListener('DOMContentLoaded', () => {
  renderNav();
  startParticles();
});
