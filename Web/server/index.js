// Serveur compagnon de Simon Arcade
// - Site statique (../public)
// - API REST : scores (leaderboard) et articles du mini-blog
// - WebSocket /ws : la borne (role=arcade) diffuse la partie en cours,
//   les visiteurs (role=viewer) la suivent et peuvent saboter la roue.

const http = require('http');
const path = require('path');
const fs = require('fs');
const express = require('express');
const { WebSocketServer } = require('ws');
const { GAME_MODES, addScore, topScores, recentScores, modeRecords } = require('./db');
const { SabotageArbiter, VIEWER_COOLDOWN_MS, sabotageAllowed } = require('./sabotage');
const { keyMatches, RateLimiter } = require('./auth');

const PORT = process.env.PORT || 5000;
const PUBLIC_DIR = path.join(__dirname, '..', 'public');
const POSTS_DIR = path.join(__dirname, '..', 'content', 'posts');

const app = express();
// Derrière nginx : l'adresse du visiteur est dans X-Forwarded-For
app.set('trust proxy', 'loopback');
app.use(express.json({ limit: '10kb' }));

// CORS ouvert : la borne (WebGL) et l'éditeur Unity appellent l'API depuis une autre origine
app.use('/api', (req, res, next) => {
  res.set('Access-Control-Allow-Origin', '*');
  res.set('Access-Control-Allow-Headers', 'Content-Type');
  res.set('Access-Control-Allow-Methods', 'GET, POST, OPTIONS');
  if (req.method === 'OPTIONS') return res.sendStatus(204);
  next();
});

// ---------- Scores ----------

function cleanTag(tag) {
  // Même alphabet que la saisie du pseudo sur la borne (HighscoreNameInput) : lettres, chiffres, ♥ et _
  const t = String(tag || '').toUpperCase().replace(/[^A-Z0-9♥_]/g, '').slice(0, 3);
  return t || '???';
}

const scoreLimiter = new RateLimiter(10, 60_000);

app.post('/api/scores', (req, res) => {
  const { player_tag, score, game_mode, key } = req.body || {};
  if (!scoreLimiter.allow(req.ip)) return res.status(429).json({ error: 'trop de scores envoyés' });
  if (!keyMatches(key)) return res.status(403).json({ error: 'clé invalide' });
  const value = Number(score);
  if (!Number.isInteger(value) || value <= 0 || value > 10_000_000) {
    return res.status(400).json({ error: 'score invalide' });
  }
  if (!GAME_MODES.includes(game_mode)) {
    return res.status(400).json({ error: 'game_mode inconnu' });
  }
  const entry = addScore(cleanTag(player_tag), value, game_mode);
  // La borne le reçoit aussi : son menu affiche le même record que le site
  const message = { type: 'score:new', entry };
  broadcastViewers(message);
  send(arcade, message);
  res.status(201).json(entry);
});

app.get('/api/records', (req, res) => res.json({ records: modeRecords() }));

app.get('/api/scores', (req, res) => {
  const limit = Math.min(50, Math.max(1, parseInt(req.query.limit, 10) || 10));
  if (req.query.mode) {
    if (!GAME_MODES.includes(req.query.mode)) return res.status(400).json({ error: 'mode inconnu' });
    return res.json(topScores(req.query.mode, limit));
  }
  res.json(recentScores(limit));
});

app.get('/api/modes', (req, res) => res.json(GAME_MODES));

// ---------- Mini-blog (fichiers Markdown dans content/posts) ----------

function parsePost(file) {
  const raw = fs.readFileSync(path.join(POSTS_DIR, file), 'utf8').replace(/\r\n/g, '\n');
  const meta = { slug: file.replace(/\.md$/, '') };
  let body = raw;
  const m = raw.match(/^---\n([\s\S]*?)\n---\n?/);
  if (m) {
    for (const line of m[1].split('\n')) {
      const i = line.indexOf(':');
      if (i > 0) meta[line.slice(0, i).trim()] = line.slice(i + 1).trim();
    }
    body = raw.slice(m[0].length);
  }
  return { ...meta, body };
}

app.get('/api/posts', (req, res) => {
  let files = [];
  try { files = fs.readdirSync(POSTS_DIR).filter(f => f.endsWith('.md')); } catch { /* pas encore d'articles */ }
  const posts = files.map(parsePost).sort((a, b) => String(b.date).localeCompare(String(a.date)));
  res.json(posts);
});

app.use(express.static(PUBLIC_DIR, { extensions: ['html'] }));

// ---------- WebSocket temps réel ----------

const server = http.createServer(app);
const wss = new WebSocketServer({ server, path: '/ws' });
const arbiter = new SabotageArbiter();

let arcade = null; // connexion de la borne (une seule à la fois)
const viewers = new Set();
let game = { live: false, mode: null, round: 0, score: 0, player: 1 };

function send(ws, msg) {
  if (ws && ws.readyState === ws.OPEN) ws.send(JSON.stringify(msg));
}

function broadcastViewers(msg) {
  const data = JSON.stringify(msg);
  for (const v of viewers) if (v.readyState === v.OPEN) v.send(data);
}

function stateMessage() {
  const locked = game.live && !sabotageAllowed(game.mode); // la page Live grise alors les sabotages
  return { type: 'state', arcadeOnline: !!arcade, viewers: viewers.size, game, sabotage: { ...arbiter.snapshot(), locked } };
}

function feed(text, kind = 'info') {
  broadcastViewers({ type: 'feed', text, kind, at: Date.now() });
}

function cleanNick(nick) {
  const n = String(nick || '').replace(/[^\p{L}\p{N} _-]/gu, '').trim().slice(0, 12);
  return n || 'Anonyme';
}

function parse(data) {
  try { return JSON.parse(data); } catch { return null; }
}

function handleArcadeMessage(msg) {
  switch (msg.type) {
    case 'game:start':
      game = { live: true, mode: msg.mode, round: 0, score: 0, player: 1 };
      arbiter.reset();
      feed(`Nouvelle partie lancée en mode ${msg.mode} !`, 'start');
      break;
    case 'game:round':
      game.round = msg.round | 0;
      game.score = msg.score | 0;
      if (msg.player) game.player = msg.player | 0;
      break;
    case 'game:over':
      game.live = false;
      game.score = msg.score | 0;
      feed(`GAME OVER (${msg.reason || '?'}) — ${game.score} pts au round ${game.round}.`, 'over');
      break;
    case 'game:idle':
      game.live = false;
      break;
    case 'sabotage:applied':
      feed(`💥 Le sabotage de ${cleanNick(msg.by)} frappe la roue !`, 'hit');
      break;
    default:
      return;
  }
  broadcastViewers(stateMessage());
}

function handleViewerMessage(ws, msg) {
  if (msg.type !== 'sabotage:request') return;
  // anti-spam brut : 1 message / 300 ms par connexion
  const now = Date.now();
  if (now - (ws.lastMsg || 0) < 300) return;
  ws.lastMsg = now;

  const nick = cleanNick(msg.nick);
  // Le jeu ignorerait le sabotage : on refuse avant de prélever l'énergie
  if (game.live && !sabotageAllowed(game.mode)) {
    return send(ws, { type: 'sabotage:rejected', reason: 'Ce mode se joue sans sabotage.' });
  }
  const result = arbiter.request(msg.kind, ws, game.live && !!arcade, now);
  if (!result.ok) return send(ws, { type: 'sabotage:rejected', reason: result.reason });

  send(arcade, { type: 'sabotage', kind: msg.kind, by: nick });
  send(ws, { type: 'sabotage:accepted', kind: msg.kind, cooldown: VIEWER_COOLDOWN_MS });
  feed(`${nick} ${result.label} !`, 'sabotage');
  broadcastViewers(stateMessage());
}

wss.on('connection', (ws, req) => {
  const role = new URL(req.url, 'http://x').searchParams.get('role');
  ws.isAlive = true;
  ws.on('pong', () => { ws.isAlive = true; });

  if (role === 'arcade') {
    // La borne n'est acceptée qu'après un premier message portant la bonne clé
    const helloTimeout = setTimeout(() => { if (arcade !== ws) ws.terminate(); }, 5000);
    ws.on('message', data => {
      const msg = parse(data);
      if (!msg) return;
      if (arcade === ws) return handleArcadeMessage(msg);
      if (msg.type !== 'hello' || !keyMatches(msg.key)) return ws.close(4003, 'clé invalide');
      if (arcade) arcade.terminate();
      arcade = ws;
      console.log('[ws] borne connectée');
      broadcastViewers(stateMessage());
    });
    ws.on('close', () => {
      clearTimeout(helloTimeout);
      if (arcade === ws) {
        arcade = null;
        game.live = false;
        console.log('[ws] borne déconnectée');
        broadcastViewers(stateMessage());
      }
    });
  } else {
    viewers.add(ws);
    send(ws, stateMessage());
    ws.on('message', data => { const msg = parse(data); if (msg) handleViewerMessage(ws, msg); });
    ws.on('close', () => viewers.delete(ws));
  }
  broadcastViewers(stateMessage());
});

// Régénération de la jauge + diffusion périodique de l'état
let lastTick = Date.now();
setInterval(() => {
  const now = Date.now();
  arbiter.tick((now - lastTick) / 1000, viewers.size, game.live && !!arcade);
  lastTick = now;
  broadcastViewers(stateMessage());
}, 1000);

// Détection des connexions mortes
setInterval(() => {
  for (const ws of wss.clients) {
    if (!ws.isAlive) { ws.terminate(); continue; }
    ws.isAlive = false;
    ws.ping();
  }
}, 15000);

server.listen(PORT, () => {
  console.log(`Simon Arcade — serveur compagnon sur http://localhost:${PORT}`);
  if (!process.env.ARCADE_KEY) console.warn('ARCADE_KEY absente : les scores sont acceptés sans clé (à définir en production).');
});
