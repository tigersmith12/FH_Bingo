/**
 * Seeded randomness. Cards must be reproducible from their seed, so nothing in
 * card generation may call Math.random(). mulberry32 is small, fast, and good
 * enough for shuffling a few hundred species.
 */

export interface Rng {
  /** Next float in [0, 1). */
  next(): number;
}

/** Folds any finite number (floats, negatives, out-of-range) to a uint32 seed. */
export function normalizeSeed(seed: number): number {
  if (!Number.isFinite(seed)) return 0;
  return Math.trunc(seed) >>> 0;
}

/** mulberry32 (Tommy Ettinger's 32-bit state, 32-bit output generator; public domain). */
export function createRng(seed: number): Rng {
  let state = normalizeSeed(seed);
  return {
    next(): number {
      state = (state + 0x6d2b79f5) >>> 0;
      let t = state;
      t = Math.imul(t ^ (t >>> 15), t | 1);
      t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
      return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
    },
  };
}

/** Fisher–Yates shuffle on a copy; the input is left untouched. */
export function shuffle<T>(items: readonly T[], rng: Rng): T[] {
  const result = items.slice();
  for (let i = result.length - 1; i > 0; i -= 1) {
    const j = Math.floor(rng.next() * (i + 1));
    const tmp = result[i] as T;
    result[i] = result[j] as T;
    result[j] = tmp;
  }
  return result;
}
