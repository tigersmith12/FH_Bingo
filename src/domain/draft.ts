import type { Catalog } from './types.ts';

/**
 * Parsing for FisherHUB Mod `drafts/<uuid>.json` catch files.
 *
 * Each draft records a single caught fish. The fields we care about for
 * auto-marking bingo cells:
 *   - snapshot.fields.fishGameId.normalized.id   → in-game fish id (matches
 *     catalog Species.gameId)
 *   - snapshot.fields.mapGameId.normalized.id    → in-game map id (optional
 *     scope filter)
 *   - caughtAtUtc                                → when it was caught
 */

export interface DraftCatch {
  /** In-game fish id from the draft. */
  gameId: number;
  /** Resolved catalog species id (CardCell.speciesId). Filled by resolveCatches. */
  catalogId: number;
  /** In-game map id, if the draft mapped it. */
  mapId: number | null;
  /** Weight in grams, if available. */
  weightGrams: number | null;
  /** Length in cm, if available. */
  lengthCm: number | null;
  /** ISO timestamp of the catch. */
  caughtAtUtc: string;
}

/** Parse one draft JSON string into a raw catch (catalogId unresolved). */
export function parseDraftText(text: string): DraftCatch | null {
  try {
    const d = JSON.parse(text);
    if (!d || typeof d !== 'object') return null;

    const fields = (d as Record<string, unknown>).snapshot
      ? (d as Record<string, unknown>).snapshot as Record<string, unknown>
      : null;
    if (!fields || typeof fields !== 'object') return null;

    const fFields = (fields as Record<string, unknown>).fields;
    if (!fFields || typeof fFields !== 'object') return null;

    const fishGameId = (fFields as Record<string, unknown>).fishGameId
      ? ((fFields as Record<string, unknown>).fishGameId as Record<string, unknown>).normalized
      : null;
    const mapGameId = (fFields as Record<string, unknown>).mapGameId
      ? ((fFields as Record<string, unknown>).mapGameId as Record<string, unknown>).normalized
      : null;
    const weightGrams = (fFields as Record<string, unknown>).weightGrams
      ? ((fFields as Record<string, unknown>).weightGrams as Record<string, unknown>).normalized
      : null;
    const lengthCm = (fFields as Record<string, unknown>).lengthCm
      ? ((fFields as Record<string, unknown>).lengthCm as Record<string, unknown>).normalized
      : null;

    const caughtAtUtc = (d as Record<string, unknown>).caughtAtUtc;

    const gameIdRaw: unknown =
      fishGameId && typeof fishGameId === 'object' && 'id' in fishGameId
        ? (fishGameId as { id: unknown }).id
        : null;
    const gameId: number | null = typeof gameIdRaw === 'number' ? gameIdRaw : null;
    if (gameId === null || !Number.isFinite(gameId)) return null;

    const mapIdRaw: unknown =
      mapGameId && typeof mapGameId === 'object' && 'id' in mapGameId
        ? (mapGameId as { id: unknown }).id
        : null;
    const mapId: number | null = typeof mapIdRaw === 'number' ? mapIdRaw : null;

    return {
      gameId,
      catalogId: -1, // resolved against the catalog later
      mapId,
      weightGrams: typeof weightGrams === 'number' ? weightGrams : null,
      lengthCm: typeof lengthCm === 'number' ? lengthCm : null,
      caughtAtUtc: typeof caughtAtUtc === 'string' ? caughtAtUtc : '',
    };
  } catch {
    return null;
  }
}

/**
 * Resolve raw draft catches against the catalog: map each gameId to its
 * catalog species id. Deduplicates by gameId.
 */
export function resolveCatches(
  rawCatches: DraftCatch[],
  catalog: Catalog,
): { resolved: DraftCatch[]; unresolved: number[] } {
  const gameIdToCatalogId = new Map<number, number>();
  for (const fish of catalog.fish) {
    if (fish.gameId !== null) {
      gameIdToCatalogId.set(fish.gameId, fish.id);
    }
  }

  const resolved: DraftCatch[] = [];
  const unresolved: number[] = [];
  const seen = new Set<number>();

  for (const c of rawCatches) {
    if (seen.has(c.gameId)) continue;
    seen.add(c.gameId);

    const catalogId = gameIdToCatalogId.get(c.gameId);
    if (catalogId === undefined) {
      unresolved.push(c.gameId);
    } else {
      resolved.push({ ...c, catalogId });
    }
  }

  return { resolved, unresolved };
}

/** Distinct catalog species ids caught across the given drafts. */
export function caughtCatalogIds(rawCatches: DraftCatch[], catalog: Catalog): number[] {
  const { resolved } = resolveCatches(rawCatches, catalog);
  return [...new Set(resolved.map((c) => c.catalogId))];
}
