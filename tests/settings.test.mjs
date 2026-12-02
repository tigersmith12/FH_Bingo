import assert from 'node:assert/strict';
import test from 'node:test';

import {
  SETTINGS_KEYS,
  clearSetting,
  readSetting,
  writeSetting,
} from '../src/state/settings.ts';

function fakeStorage() {
  const map = new Map();
  return {
    getItem: (key) => (map.has(key) ? map.get(key) : null),
    setItem: (key, value) => void map.set(key, String(value)),
    removeItem: (key) => void map.delete(key),
    _map: map,
  };
}

test('settings round-trip through an injected storage', () => {
  const storage = fakeStorage();
  assert.equal(readSetting(storage, SETTINGS_KEYS.gameLanguage), null);
  writeSetting(storage, SETTINGS_KEYS.gameLanguage, 'Russian');
  assert.equal(readSetting(storage, SETTINGS_KEYS.gameLanguage), 'Russian');
  assert.equal(storage._map.get('fh-bingo.settings.gameLanguage'), 'Russian');
  clearSetting(storage, SETTINGS_KEYS.gameLanguage);
  assert.equal(readSetting(storage, SETTINGS_KEYS.gameLanguage), null);
});

test('settings helpers never throw when storage is missing or blocked', () => {
  assert.equal(readSetting(null, 'x'), null);
  assert.doesNotThrow(() => writeSetting(null, 'x', 'y'));
  assert.doesNotThrow(() => clearSetting(null, 'x'));

  const blocked = {
    getItem: () => {
      throw new Error('SecurityError');
    },
    setItem: () => {
      throw new Error('QuotaExceededError');
    },
    removeItem: () => {
      throw new Error('SecurityError');
    },
  };
  assert.equal(readSetting(blocked, 'x'), null);
  assert.doesNotThrow(() => writeSetting(blocked, 'x', 'y'));
  assert.doesNotThrow(() => clearSetting(blocked, 'x'));
});
