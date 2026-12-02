import { createRng, normalizeSeed, shuffle } from './rng.ts';
import type { Card, CardCell, CardScope, WinMode } from './types.ts';

/** Card side-length bounds. 5×5 is standard; 3×3 and 7×7 are selectable. */
export const MIN_CARD_SIZE = 3;
export const MAX_CARD_SIZE = 9;
export const DEFAULT_CARD_SIZE = 5;
export const DEFAULT_WIN_MODES: readonly WinMode[] = ['line'];

export type CardErrorCode =
  | 'INVALID_SIZE'
  | 'INVALID_SPECIES_ID'
  | 'DUPLICATE_SPECIES'
  | 'EMPTY_POOL'
  | 'POOL_TOO_SMALL';

/** Thrown by validation; `code` is stable so the UI can map it to a message. */
export class CardError extends Error {
  readonly code: CardErrorCode;

  constructor(code: CardErrorCode, message: string) {
    super(message);
    this.name = 'CardError';
    this.code = code;
  }
}

export interface GenerateCardOptions {
  seed: number;
  size: number;
  scope: CardScope;
  /** Species ids to draw from (see `buildPool` in catalog.ts). */
  pool: readonly number[];
  /** Map id for `map` scope. */
  poolId?: number | null;
  winModes?: readonly WinMode[];
}

export function isCardSize(size: unknown): size is number {
  return (
    typeof size === 'number' &&
    Number.isInteger(size) &&
    size >= MIN_CARD_SIZE &&
    size <= MAX_CARD_SIZE
  );
}

/** Number of distinct species a card needs: all squares minus the FREE centre. */
export function requiredSpeciesCount(size: number): number {
  const squares = size * size;
  return squares - (size % 2 === 1 ? 1 : 0);
}

export function validateCardSize(size: number): void {
  if (!isCardSize(size)) {
    throw new CardError(
      'INVALID_SIZE',
      `Card size must be an integer from ${MIN_CARD_SIZE} to ${MAX_CARD_SIZE}; got ${String(size)}.`,
    );
  }
}

/**
 * Rejects pools that cannot produce a valid card. Throws before any state is
 * created so a failed generation leaves existing cards untouched.
 */
export function validatePool(pool: readonly number[], size: number): void {
  validateCardSize(size);
  if (pool.length === 0) {
    throw new CardError('EMPTY_POOL', 'The species pool is empty.');
  }
  const seen = new Set<number>();
  for (const id of pool) {
    if (!Number.isSafeInteger(id) || id <= 0) {
      throw new CardError('INVALID_SPECIES_ID', `Species id ${String(id)} is not a positive integer.`);
    }
    if (seen.has(id)) {
      throw new CardError('DUPLICATE_SPECIES', `Species id ${id} appears more than once in the pool.`);
    }
    seen.add(id);
  }
  const required = requiredSpeciesCount(size);
  if (pool.length < required) {
    throw new CardError(
      'POOL_TOO_SMALL',
      `A ${size}×${size} card needs ${required} species, but the pool only has ${pool.length}.`,
    );
  }
}

/** Row-major index of a square. */
export function cellIndex(size: number, row: number, col: number): number {
  return row * size + col;
}

/** A square counts for a win when the player marked it or it is FREE. */
export function isDaubed(cell: CardCell): boolean {
  return cell.free || cell.marked;
}

/**
 * Draws `size × size` squares from `pool` using a seeded shuffle. Odd sizes
 * place a FREE square in the centre. Same seed + same pool + same size ⇒ same
 * card, regardless of iteration order elsewhere in the app.
 */
export function generateCard(options: GenerateCardOptions): Card {
  const { seed, size, scope, pool } = options;
  const poolId = options.poolId ?? null;
  const winModes = options.winModes ?? DEFAULT_WIN_MODES;

  validatePool(pool, size);

  const rng = createRng(seed);
  const picked = shuffle(pool, rng).slice(0, requiredSpeciesCount(size));

  const total = size * size;
  const centre = size % 2 === 1 ? (total - 1) / 2 : -1;
  const cells: CardCell[] = [];
  let next = 0;
  for (let i = 0; i < total; i += 1) {
    cells.push(
      i === centre
        ? { speciesId: null, free: true, marked: false }
        : { speciesId: picked[next++] ?? null, free: false, marked: false },
    );
  }

  return {
    version: 1,
    seed: normalizeSeed(seed),
    settings: { size, scope, poolId, winModes: winModes.slice() },
    cells,
    pool: pool.slice(),
  };
}

export const FISH_SIZE_LABELS = ['Tiny', 'Small', 'Medium', 'Large', 'Trophy'] as const;

export function generateVariantCard(options: GenerateCardOptions): Card {
  const { size, pool, seed, scope, poolId = null, winModes = ['line'] } = options;
  validateCardSize(size);
  const variants: { speciesId: number; sizeVariant: number }[] = [];
  for (const speciesId of pool) {
    for (let v = 0; v < FISH_SIZE_LABELS.length; v++) {
      variants.push({ speciesId, sizeVariant: v });
    }
  }
  const needed = requiredSpeciesCount(size);
  if (variants.length < needed) {
    throw new CardError(
      'POOL_TOO_SMALL',
      `A ${size}×${size} card needs ${needed} entries, but only ${variants.length} are available.`,
    );
  }
  const rng = createRng(seed);
  const picked = shuffle(variants, rng).slice(0, needed);
  const total = size * size;
  const centre = size % 2 === 1 ? (total - 1) / 2 : -1;
  const cells: CardCell[] = [];
  let next = 0;
  for (let i = 0; i < total; i += 1) {
    if (i === centre) {
      cells.push({ speciesId: null, free: true, marked: false });
    } else {
      const entry = picked[next++];
      cells.push({
        speciesId: entry?.speciesId ?? null,
        free: false,
        marked: false,
        sizeVariant: entry?.sizeVariant,
      });
    }
  }
  return {
    version: 1,
    seed: normalizeSeed(seed),
    settings: { size, scope, poolId, winModes: winModes.slice() },
    cells,
    pool: pool.slice(),
  };
}
