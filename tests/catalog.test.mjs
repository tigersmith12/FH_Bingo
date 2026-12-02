import assert from 'node:assert/strict';
import fs from 'node:fs';
import test from 'node:test';

import { generateCard, validatePool } from '../src/domain/card.ts';
import {
  CatalogError,
  buildPool,
  findMap,
  globalPool,
  parseCatalog,
  speciesIndex,
} from '../src/domain/catalog.ts';

// The committed factual catalog is the fixture: these tests also prove the
// data file ships in a shape the app can actually use.
const catalogJson = JSON.parse(
  fs.readFileSync(new URL('../public/data/catalog.json', import.meta.url), 'utf8'),
);

test('the committed catalog parses: 284 fish, 32 maps, unique ids', () => {
  const catalog = parseCatalog(catalogJson);
  assert.equal(catalog.catalogVersion, 1);
  assert.equal(catalog.fish.length, 284);
  assert.equal(catalog.maps.length, 32);
  assert.equal(new Set(catalog.fish.map((f) => f.id)).size, 284);
  assert.equal(new Set(catalog.maps.map((m) => m.id)).size, 32);

  const gameIds = catalog.fish.map((f) => f.gameId).filter((id) => id !== null);
  assert.equal(new Set(gameIds).size, gameIds.length, 'fish gameIds must be unique');

  // The two maps without a game mapping are exactly siteIds 22 and 24.
  const unmapped = catalog.maps.filter((m) => m.gameId === null).map((m) => m.id).sort((a, b) => a - b);
  assert.deepEqual(unmapped, [22, 24]);

  // Known source-data gap: Krokodus has no Latin name. It must still be a
  // usable species (its display name comes from the i18n tables).
  const krokodus = catalog.fish.find((f) => f.id === 354);
  assert.deepEqual(krokodus, { id: 354, gameId: 420, latinName: null });
  assert.ok(buildPool(catalog, 'custom', { speciesIds: [354] }).includes(354));

  assert.equal(findMap(catalog, 4)?.id, 4);
  assert.equal(findMap(catalog, 9999), undefined);
  assert.equal(speciesIndex(catalog).size, 284);
});

test('every map fish id is a known fish and every map can fill a 3×3 card', () => {
  const catalog = parseCatalog(catalogJson);
  const known = speciesIndex(catalog);
  for (const map of catalog.maps) {
    for (const id of map.fishIds) assert.ok(known.has(id), `map ${map.id}: fish ${id} unknown`);
    const pool = buildPool(catalog, 'map', { mapId: map.id });
    assert.equal(pool.length, new Set(map.fishIds).size);
    assert.doesNotThrow(() => validatePool(pool, 3), `map ${map.id} pool too small for 3×3`);
  }
});

test('global pool covers all 284 fish and fills every supported size', () => {
  const catalog = parseCatalog(catalogJson);
  const pool = buildPool(catalog, 'global');
  assert.deepEqual(pool, globalPool(catalog));
  assert.equal(pool.length, 284);
  for (const size of [3, 4, 5, 6, 7, 8, 9]) {
    const card = generateCard({ seed: 2026, size, scope: 'global', pool, poolId: null });
    assert.equal(card.cells.length, size * size);
  }
});

test('map scope resolves fishIds in catalog order; unknown or missing map throws', () => {
  const catalog = parseCatalog(catalogJson);
  const map4 = catalog.maps.find((m) => m.id === 4);
  assert.ok(map4);
  assert.deepEqual(buildPool(catalog, 'map', { mapId: 4 }), map4.fishIds);
  assert.throws(() => buildPool(catalog, 'map', { mapId: 9999 }), { code: 'MAP_NOT_FOUND' });
  assert.throws(() => buildPool(catalog, 'map', {}), { code: 'MAP_NOT_FOUND' });
  assert.throws(() => buildPool(catalog, 'map', { mapId: 0 }), { code: 'MAP_NOT_FOUND' });
});

test('maps with fewer than 24 species cannot fill a 5×5 card — POOL_TOO_SMALL, not a bad card', () => {
  const catalog = parseCatalog(catalogJson);
  const small = catalog.maps.find((m) => m.fishIds.length < 24);
  assert.ok(small, 'expected at least one small map in the catalog');
  assert.throws(
    () =>
      generateCard({
        seed: 1,
        size: 5,
        scope: 'map',
        pool: buildPool(catalog, 'map', { mapId: small.id }),
        poolId: small.id,
      }),
    { code: 'POOL_TOO_SMALL' },
  );
});

test('custom scope: known ids pass through, unknown ids are rejected, duplicates reported later', () => {
  const catalog = parseCatalog(catalogJson);
  // Fish ids are not contiguous (7, 8, 10… do not exist), so take real ones.
  const ids = catalog.fish.slice(0, 9).map((f) => f.id);
  assert.deepEqual(buildPool(catalog, 'custom', { speciesIds: ids }), ids);
  assert.throws(() => buildPool(catalog, 'custom', { speciesIds: [1, 99999] }), {
    code: 'UNKNOWN_SPECIES',
  });
  assert.throws(() => buildPool(catalog, 'custom', { speciesIds: [1, 7] }), {
    code: 'UNKNOWN_SPECIES',
  });
  assert.throws(() => buildPool(catalog, 'custom'), { code: 'CUSTOM_POOL_REQUIRED' });
  // buildPool does not judge size/emptiness — validatePool is the single gate.
  assert.deepEqual(buildPool(catalog, 'custom', { speciesIds: [] }), []);
  assert.throws(() => validatePool(buildPool(catalog, 'custom', { speciesIds: [] }), 3), {
    code: 'EMPTY_POOL',
  });
  assert.throws(
    () => validatePool(buildPool(catalog, 'custom', { speciesIds: [1, 1, 2] }), 3),
    { code: 'DUPLICATE_SPECIES' },
  );
});

test('parseCatalog rejects malformed input at the boundary', () => {
  const fish = [{ id: 1, gameId: null, latinName: 'X y' }];
  const maps = [{ id: 2, gameId: null, fishIds: [1] }];

  assert.throws(() => parseCatalog(null), { code: 'NOT_AN_OBJECT', name: 'CatalogError' });
  assert.throws(() => parseCatalog([]), { code: 'NOT_AN_OBJECT' });
  assert.throws(() => parseCatalog('nope'), { code: 'NOT_AN_OBJECT' });
  assert.throws(() => parseCatalog({ maps: [] }), { code: 'FISH_NOT_ARRAY' });
  assert.throws(() => parseCatalog({ fish: [] }), { code: 'MAPS_NOT_ARRAY' });
  assert.throws(() => parseCatalog({ fish: [{ id: 1 }], maps: [] }), { code: 'INVALID_FISH' });
  assert.throws(() => parseCatalog({ fish: [{ id: 1, gameId: 'x', latinName: 'X' }], maps: [] }), {
    code: 'INVALID_FISH',
  });
  assert.throws(() => parseCatalog({ fish: [{ id: 1, gameId: 1, latinName: 42 }], maps: [] }), {
    code: 'INVALID_FISH',
  });
  // An explicit null Latin name is accepted; a missing key is not.
  assert.deepEqual(parseCatalog({ fish: [{ id: 1, gameId: 1, latinName: null }], maps: [] }).fish, [
    { id: 1, gameId: 1, latinName: null },
  ]);
  assert.throws(
    () => parseCatalog({ fish: [{ id: 1, gameId: null, latinName: 'X' }, { id: 1, gameId: 2, latinName: 'Y' }], maps: [] }),
    { code: 'DUPLICATE_FISH_ID' },
  );
  assert.throws(() => parseCatalog({ fish: [], maps: [{ id: 1, gameId: null, fishIds: [1, 'x'] }] }), {
    code: 'INVALID_MAP',
  });
  assert.throws(
    () => parseCatalog({ fish: [], maps: [{ id: 1, gameId: null, fishIds: [] }, { id: 1, gameId: null, fishIds: [] }] }),
    { code: 'DUPLICATE_MAP_ID' },
  );
  assert.throws(() => parseCatalog({ fish: 'x', maps: [] }), (error) => {
    assert.ok(error instanceof CatalogError);
    return true;
  });

  const ok = parseCatalog({ fish, maps });
  assert.equal(ok.catalogVersion, 0, 'missing catalogVersion degrades to 0, not a crash');
  assert.deepEqual(ok.fish, fish);
  assert.deepEqual(ok.maps, maps);
});
