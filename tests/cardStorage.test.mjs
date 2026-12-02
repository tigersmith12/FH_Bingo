import assert from 'node:assert/strict';
import test from 'node:test';
import { generateCard } from '../src/domain/card.ts';
import { CARD_STORAGE_KEYS, clearCard, loadCard, loadCardSettings, saveCard, saveCardSettings } from '../src/state/cardStorage.ts';

function memoryStorage() {
  const map = new Map();
  return {
    getItem: (k) => (map.has(k) ? map.get(k) : null),
    setItem: (k, v) => map.set(k, String(v)),
    removeItem: (k) => map.delete(k),
  };
}

test('saveCard and loadCard round-trip a valid card', () => {
  const storage = memoryStorage();
  const card = generateCard({ size: 3, pool: [1, 2, 3, 4, 5, 6, 7, 8], seed: 123, scope: { kind: 'global' } });
  saveCard(card, storage);
  assert.deepEqual(loadCard(storage), card);
  clearCard(storage);
  assert.equal(loadCard(storage), null);
});

test('loadCard clears corrupt JSON or invalid card shapes and returns null', () => {
  const storage = memoryStorage();
  storage.setItem(CARD_STORAGE_KEYS.currentCard, '{bad json');
  assert.equal(loadCard(storage), null);
  assert.equal(storage.getItem(CARD_STORAGE_KEYS.currentCard), null);

  storage.setItem(CARD_STORAGE_KEYS.currentCard, JSON.stringify({ size: 99, cells: [] }));
  assert.equal(loadCard(storage), null);
  assert.equal(storage.getItem(CARD_STORAGE_KEYS.currentCard), null);
});

test('saveCardSettings and loadCardSettings round-trip', () => {
  const storage = memoryStorage();
  saveCardSettings({ size: 5, scopeKind: 'map', mapId: 12 }, storage);
  assert.deepEqual(loadCardSettings(storage), { size: 5, scopeKind: 'map', mapId: 12 });
});
