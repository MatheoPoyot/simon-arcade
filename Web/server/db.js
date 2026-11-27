// Stockage des scores dans SQLite (module natif node:sqlite, aucune dépendance à compiler)
const path = require('path');
const fs = require('fs');
const { DatabaseSync } = require('node:sqlite');

const DATA_DIR = path.join(__dirname, 'data');
fs.mkdirSync(DATA_DIR, { recursive: true });

const db = new DatabaseSync(path.join(DATA_DIR, 'scores.db'));

db.exec(`
  CREATE TABLE IF NOT EXISTS scores (
    id         INTEGER PRIMARY KEY AUTOINCREMENT,
    player_tag TEXT    NOT NULL,
    score      INTEGER NOT NULL,
    game_mode  TEXT    NOT NULL,
    created_at TEXT    NOT NULL DEFAULT (datetime('now'))
  );
  CREATE INDEX IF NOT EXISTS idx_scores_mode_score ON scores (game_mode, score DESC);
`);

// Noms des modes tels qu'envoyés par l'enum GameMode de Unity
// Modes classés. Le Duo Classique se joue sans score : ses anciens scores restent en base mais ne sont plus servis
const GAME_MODES = ['ArcadeEvolution', 'TurboBPM', 'ContinuousRotate', 'ContinuousSwap', 'PureClassic'];

const insertStmt = db.prepare('INSERT INTO scores (player_tag, score, game_mode) VALUES (?, ?, ?)');
const topStmt = db.prepare('SELECT id, player_tag, score, game_mode, created_at FROM scores WHERE game_mode = ? ORDER BY score DESC, id ASC LIMIT ?');
const recentStmt = db.prepare('SELECT id, player_tag, score, game_mode, created_at FROM scores ORDER BY id DESC LIMIT ?');

function addScore(playerTag, score, gameMode) {
  const info = insertStmt.run(playerTag, score, gameMode);
  return { id: Number(info.lastInsertRowid), player_tag: playerTag, score, game_mode: gameMode, created_at: new Date().toISOString() };
}

function topScores(gameMode, limit) {
  return topStmt.all(gameMode, limit);
}

function recentScores(limit) {
  return recentStmt.all(limit);
}

// Meilleur score de chaque mode, départagé comme le classement (le plus ancien d'abord)
function modeRecords() {
  return GAME_MODES.flatMap(mode => topStmt.all(mode, 1));
}

module.exports = { GAME_MODES, addScore, topScores, recentScores, modeRecords };
