// Clé partagée avec la borne (variable d'environnement ARCADE_KEY) et limite de débit
const crypto = require('crypto');

const hash = value => crypto.createHash('sha256').update(String(value)).digest();

// Sans ARCADE_KEY (développement local), tout est accepté
function keyMatches(key, expected = process.env.ARCADE_KEY) {
  return !expected || crypto.timingSafeEqual(hash(key ?? ''), hash(expected));
}

class RateLimiter {
  constructor(max, windowMs) {
    this.max = max;
    this.windowMs = windowMs;
    this.hits = new Map();
  }

  allow(id, now = Date.now()) {
    for (const [k, times] of this.hits) if (now - times[times.length - 1] >= this.windowMs) this.hits.delete(k);
    const recent = (this.hits.get(id) || []).filter(t => now - t < this.windowMs);
    if (recent.length >= this.max) return false;
    recent.push(now);
    this.hits.set(id, recent);
    return true;
  }
}

module.exports = { keyMatches, RateLimiter };
