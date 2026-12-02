import assert from 'node:assert/strict';
import test from 'node:test';

import {
  CardError,
  MAX_CARD_SIZE,
  MIN_CARD_SIZE,
  generateCard,
  isCardSize,
  isDaubed,
  requiredSpeciesCount,
  validateCardSize,
  validatePool,
} from '../src/domain/card.ts';
import { createRng, normalizeSeed, shuffle } from '../src/domain/rng.ts';

const POOL = Array.from({ length: 40 }, (_, i) => i + 1);
/** Large enough for every supported size (9×9 needs 80 species). */
const BIG_POOL = Array.from({ length: 100 }, (_, i) => i + 1);

test('mulberry32 is deterministic for a seed and differs across seeds', () => {
  const a = createRng(42);
  const b = createRng(42);
  const c = createRng(43);
  const seqA = Array.from({ length: 8 }, () => a.next());
  const seqB = Array.from({ length: 8 }, () => b.next());
  const seqC = Array.from({ length: 8 }, () => c.next());

  assert.deepEqual(seqA, seqB);
  assert.notDeepEqual(seqA, seqC);
  for (const value of seqA) assert.ok(value >= 0 && value < 1, `out of range: ${value}`);
});

test('normalizeSeed folds floats, negatives and non-finite values to uint32', () => {
  assert.equal(normalizeSeed(-1), 4294967295);
  assert.equal(normalizeSeed(3.9), 3);
  assert.equal(normalizeSeed(NaN), 0);
  assert.equal(normalizeSeed(Infinity), 0);
  assert.equal(normalizeSeed(2 ** 32 + 7), 7);
  assert.equal(createRng(2 ** 32 + 7).next(), createRng(7).next());
});

test('shuffle is a seeded permutation and leaves its input untouched', () => {
  const shuffled = shuffle(POOL, createRng(7));
  assert.deepEqual([...shuffled].sort((x, y) => x - y), POOL);
  assert.notDeepEqual(shuffled, POOL);
  assert.deepEqual(shuffle(POOL, createRng(7)), shuffled);
  assert.deepEqual(POOL, Array.from({ length: 40 }, (_, i) => i + 1));
  assert.deepEqual(shuffle([], createRng(1)), []);
  assert.deepEqual(shuffle([1], createRng(1)), [1]);
});

test('card sizes are bounded to 3..9 integers', () => {
  assert.equal(MIN_CARD_SIZE, 3);
  assert.equal(MAX_CARD_SIZE, 9);
  for (const ok of [3, 4, 5, 6, 7, 8, 9]) assert.ok(isCardSize(ok));
  for (const bad of [0, 1, 2, 10, 11, 2.5, '5', null, undefined, NaN]) {
    assert.equal(isCardSize(bad), false, `should reject ${String(bad)}`);
  }
  assert.throws(() => validateCardSize(2), { code: 'INVALID_SIZE', name: 'CardError' });
  assert.throws(() => validateCardSize(10), { code: 'INVALID_SIZE' });
  assert.doesNotThrow(() => validateCardSize(5));
});

test('required species count accounts for the FREE centre on odd sizes', () => {
  assert.equal(requiredSpeciesCount(3), 8);
  assert.equal(requiredSpeciesCount(4), 16);
  assert.equal(requiredSpeciesCount(5), 24);
  assert.equal(requiredSpeciesCount(6), 36);
  assert.equal(requiredSpeciesCount(7), 48);
});

test('generateCard is reproducible from seed + settings + pool', () => {
  const a = generateCard({ seed: 1234, size: 5, scope: 'global', pool: POOL });
  const b = generateCard({ seed: 1234, size: 5, scope: 'global', pool: POOL });
  const c = generateCard({ seed: 1235, size: 5, scope: 'global', pool: POOL });

  assert.deepEqual(a, b);
  assert.notDeepEqual(a.cells, c.cells);
  assert.equal(a.version, 1);
  assert.equal(a.seed, 1234);
  assert.deepEqual(a.settings, { size: 5, scope: 'global', poolId: null, winModes: ['line'] });
  assert.deepEqual(a.pool, POOL);
});

test('odd sizes get a FREE centre; even sizes do not; species are distinct pool members', () => {
  for (const size of [3, 5, 7, 9]) {
    const card = generateCard({ seed: 99, size, scope: 'global', pool: BIG_POOL });
    assert.equal(card.cells.length, size * size);
    const centre = (size * size - 1) / 2;
    assert.deepEqual(card.cells[centre], { speciesId: null, free: true, marked: false });
    assert.ok(isDaubed(card.cells[centre]));

    const ids = card.cells.filter((cell) => !cell.free).map((cell) => cell.speciesId);
    assert.equal(ids.length, requiredSpeciesCount(size));
    assert.equal(new Set(ids).size, ids.length, 'species repeated on card');
    for (const id of ids) assert.ok(BIG_POOL.includes(id), `species ${id} not from pool`);
    assert.ok(card.cells.every((cell) => cell.marked === false), 'fresh card must be unmarked');
  }
  for (const size of [4, 6, 8]) {
    const card = generateCard({ seed: 99, size, scope: 'global', pool: BIG_POOL });
    assert.ok(card.cells.every((cell) => !cell.free && typeof cell.speciesId === 'number'));
  }
});

test('a pool exactly the required size is used in full; options pass through', () => {
  const exact = POOL.slice(0, 24);
  const card = generateCard({
    seed: 5,
    size: 5,
    scope: 'custom',
    pool: exact,
    winModes: ['line', 'blackout'],
  });
  assert.deepEqual(
    card.cells.filter((cell) => !cell.free).map((cell) => cell.speciesId).sort((x, y) => x - y),
    exact,
  );
  assert.deepEqual(card.settings.winModes, ['line', 'blackout']);
  assert.equal(card.settings.poolId, null);

  const mapCard = generateCard({ seed: 1, size: 5, scope: 'map', pool: POOL, poolId: 4 });
  assert.equal(mapCard.settings.poolId, 4);
  assert.deepEqual(mapCard.settings.winModes, ['line']);
});

test('pool validation rejects bad pools before any card exists', () => {
  assert.throws(() => generateCard({ seed: 1, size: 5, scope: 'global', pool: [] }), {
    code: 'EMPTY_POOL',
  });
  assert.throws(
    () => generateCard({ seed: 1, size: 5, scope: 'custom', pool: POOL.slice(0, 23) }),
    { code: 'POOL_TOO_SMALL' },
  );
  assert.throws(
    () => generateCard({ seed: 1, size: 5, scope: 'custom', pool: [...POOL.slice(0, 23), 3] }),
    { code: 'DUPLICATE_SPECIES' },
  );
  assert.throws(() => validatePool([1, 2, 2.5, 3], 3), { code: 'INVALID_SPECIES_ID' });
  assert.throws(() => validatePool([1, 0, 3], 3), { code: 'INVALID_SPECIES_ID' });
  assert.throws(() => validatePool([1, -4, 3], 3), { code: 'INVALID_SPECIES_ID' });
  assert.throws(() => generateCard({ seed: 1, size: 2, scope: 'global', pool: POOL }), {
    code: 'INVALID_SIZE',
  });

  // 4×4 has no FREE square, so it needs all 16 species; 3×3 needs 8.
  assert.throws(() => validatePool([1, 2, 3, 4, 5, 6, 7, 8], 4), { code: 'POOL_TOO_SMALL' });
  assert.doesNotThrow(() => validatePool([1, 2, 3, 4, 5, 6, 7, 8], 3));

  assert.throws(() => validatePool([1, 1], 3), (error) => {
    assert.ok(error instanceof CardError);
    assert.ok(error instanceof Error);
    assert.match(error.message, /more than once/);
    return true;
  });
});
