const test = require('node:test');
const assert = require('node:assert');
const { keyMatches, RateLimiter } = require('./auth');
const { SabotageArbiter, sabotageAllowed } = require('./sabotage');

test('clé : ouverte sans ARCADE_KEY, exacte sinon', () => {
  assert.ok(keyMatches(undefined, ''));
  assert.ok(keyMatches('abc', 'abc'));
  assert.ok(!keyMatches('abd', 'abc'));
  assert.ok(!keyMatches(undefined, 'abc'));
});

test('débit : bloque au-delà du maximum, par adresse, puis se libère', () => {
  const l = new RateLimiter(2, 1000);
  assert.ok(l.allow('a', 0));
  assert.ok(l.allow('a', 1));
  assert.ok(!l.allow('a', 2));
  assert.ok(l.allow('b', 2));
  assert.ok(l.allow('a', 1001));
});

test('sabotages café et canard : coût prélevé sur la jauge', () => {
  for (const [kind, cost] of [['coffee', 35], ['duck', 45]]) {
    const a = new SabotageArbiter();
    a.energy = cost - 1;
    assert.ok(!a.request(kind, {}, true, 100000).ok);
    a.energy = cost;
    assert.ok(a.request(kind, {}, true, 100000).ok);
    assert.strictEqual(a.energy, 0);
  }
});

test('modes sans sabotage : Pur Classique et Duo Classique', () => {
  assert.ok(!sabotageAllowed('PureClassic'));
  assert.ok(!sabotageAllowed('ClassicDuo'));
  assert.ok(sabotageAllowed('ArcadeEvolution'));
});
