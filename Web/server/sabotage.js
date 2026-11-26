// Arbitre des sabotages : jauge d'énergie partagée par tous les spectateurs + cooldowns.
// Seuls les sabotages acceptés ici sont relayés à la borne.

const SABOTAGES = {
  rotate:   { cost: 30, label: 'a fait TOURNER la roue' },
  swap:     { cost: 30, label: 'a PERMUTÉ deux couleurs' },
  speed:    { cost: 40, label: 'a lancé le TURBO' },
  coffee:   { cost: 35, label: 'a renversé son CAFÉ' },
  duck:     { cost: 45, label: 'a lâché le CANARD' },
  blackout: { cost: 50, label: 'a provoqué un BLACKOUT' }
};

// Modes où le jeu ignore les sabotages (GameManager.SabotageAllowed côté Unity)
const SABOTAGE_FREE_MODES = ['PureClassic', 'ClassicDuo'];
const sabotageAllowed = mode => !SABOTAGE_FREE_MODES.includes(mode);

const MAX_ENERGY = 100;
const BASE_REGEN = 4;          // énergie / seconde avec 1 spectateur
const REGEN_PER_VIEWER = 1.5;  // bonus par spectateur supplémentaire
const MAX_REGEN = 12;
const GLOBAL_COOLDOWN_MS = 6000;
const VIEWER_COOLDOWN_MS = 12000;

class SabotageArbiter {
  constructor() {
    this.energy = 0;
    this.lastGlobal = 0;
  }

  tick(dtSeconds, viewerCount, gameLive) {
    if (!gameLive || viewerCount === 0) return;
    const regen = Math.min(MAX_REGEN, BASE_REGEN + Math.max(0, viewerCount - 1) * REGEN_PER_VIEWER);
    this.energy = Math.min(MAX_ENERGY, this.energy + regen * dtSeconds);
  }

  reset() {
    this.energy = 0;
    this.lastGlobal = 0;
  }

  // viewer : objet de connexion qui porte lastSabotage
  request(kind, viewer, gameLive, now = Date.now()) {
    const def = SABOTAGES[kind];
    if (!def) return { ok: false, reason: 'Sabotage inconnu.' };
    if (!gameLive) return { ok: false, reason: "Aucune partie en cours sur la borne." };
    if (now - (viewer.lastSabotage || 0) < VIEWER_COOLDOWN_MS) {
      const s = Math.ceil((VIEWER_COOLDOWN_MS - (now - viewer.lastSabotage)) / 1000);
      return { ok: false, reason: `Patience ! Encore ${s}s avant ton prochain sabotage.` };
    }
    if (now - this.lastGlobal < GLOBAL_COOLDOWN_MS) return { ok: false, reason: 'La roue récupère… réessaie dans un instant.' };
    if (this.energy < def.cost) return { ok: false, reason: "Pas assez d'énergie dans la jauge." };

    this.energy -= def.cost;
    this.lastGlobal = now;
    viewer.lastSabotage = now;
    return { ok: true, label: def.label };
  }

  snapshot(now = Date.now()) {
    return {
      energy: Math.round(this.energy),
      max: MAX_ENERGY,
      costs: Object.fromEntries(Object.entries(SABOTAGES).map(([k, v]) => [k, v.cost])),
      globalCooldown: Math.max(0, GLOBAL_COOLDOWN_MS - (now - this.lastGlobal))
    };
  }
}

module.exports = { SabotageArbiter, SABOTAGES, VIEWER_COOLDOWN_MS, sabotageAllowed };
