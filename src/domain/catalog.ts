import type { CardScope, Catalog, MapInfo, Species } from './types.ts';

export type CatalogErrorCode =
  | 'NOT_AN_OBJECT'
  | 'FISH_NOT_ARRAY'
  | 'MAPS_NOT_ARRAY'
  | 'INVALID_FISH'
  | 'INVALID_MAP'
  | 'DUPLICATE_FISH_ID'
  | 'DUPLICATE_MAP_ID'
  | 'MAP_NOT_FOUND'
  | 'UNKNOWN_SPECIES'
  | 'CUSTOM_POOL_REQUIRED';

export class CatalogError extends Error {
  readonly code: CatalogErrorCode;

  constructor(code: CatalogErrorCode, message: string) {
    super(message);
    this.name = 'CatalogError';
    this.code = code;
  }
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function isId(value: unknown): value is number {
  return Number.isSafeInteger(value) && (value as number) > 0;
}

/** Optional game id: a positive integer or an explicit null. */
function isGameId(value: unknown): value is number | null {
  return value === null || isId(value);
}

/**
 * Boundary validation for catalog JSON. Accepts exactly the shape documented in
 * `public/data/README.md` and throws `CatalogError` for anything else, so a
 * malformed file can never leak into card generation.
 */
export function parseCatalog(input: unknown): Catalog {
  if (!isRecord(input)) {
    throw new CatalogError('NOT_AN_OBJECT', 'Catalog must be a JSON object.');
  }
  if (!Array.isArray(input.fish)) {
    throw new CatalogError('FISH_NOT_ARRAY', 'Catalog "fish" must be an array.');
  }
  if (!Array.isArray(input.maps)) {
    throw new CatalogError('MAPS_NOT_ARRAY', 'Catalog "maps" must be an array.');
  }

  const fishIds = new Set<number>();
  const fish: Species[] = input.fish.map((entry, index) => {
    // latinName may be an explicit null (source has none) but must be present.
    if (
      !isRecord(entry) ||
      !isId(entry.id) ||
      !isGameId(entry.gameId) ||
      (entry.latinName !== null && typeof entry.latinName !== 'string')
    ) {
      throw new CatalogError(
        'INVALID_FISH',
        `fish[${index}] needs a positive id, a gameId (or null) and a latinName (string or null).`,
      );
    }
    if (fishIds.has(entry.id)) {
      throw new CatalogError('DUPLICATE_FISH_ID', `Fish id ${entry.id} appears more than once.`);
    }
    fishIds.add(entry.id);
    return { id: entry.id, gameId: entry.gameId, latinName: entry.latinName };
  });

  const mapIds = new Set<number>();
  const maps: MapInfo[] = input.maps.map((entry, index) => {
    if (
      !isRecord(entry) ||
      !isId(entry.id) ||
      !isGameId(entry.gameId) ||
      !Array.isArray(entry.fishIds) ||
      !entry.fishIds.every(isId)
    ) {
      throw new CatalogError('INVALID_MAP', `maps[${index}] is missing id/gameId/fishIds.`);
    }
    if (mapIds.has(entry.id)) {
      throw new CatalogError('DUPLICATE_MAP_ID', `Map id ${entry.id} appears more than once.`);
    }
    mapIds.add(entry.id);
    return { id: entry.id, gameId: entry.gameId, fishIds: entry.fishIds.slice() };
  });

  const catalogVersion = isId(input.catalogVersion) ? input.catalogVersion : 0;
  return { catalogVersion, fish, maps };
}

export function speciesIndex(catalog: Catalog): ReadonlyMap<number, Species> {
  return new Map(catalog.fish.map((species) => [species.id, species] as const));
}

export function findMap(catalog: Catalog, mapId: number): MapInfo | undefined {
  return catalog.maps.find((map) => map.id === mapId);
}

/** Every fish id in catalog order — the `global` pool. */
export function globalPool(catalog: Catalog): number[] {
  return catalog.fish.map((species) => species.id);
}

/** Keeps first occurrence, drops ids unknown to the catalog. */
function knownUnique(ids: readonly number[], known: ReadonlySet<number>): number[] {
  const result: number[] = [];
  for (const id of ids) {
    if (known.has(id) && !result.includes(id)) result.push(id);
  }
  return result;
}

export interface BuildPoolOptions {
  /** Required for `map` scope. */
  mapId?: number;
  /** Required for `custom` scope. */
  speciesIds?: readonly number[];
}

/**
 * Resolves a scope to a concrete list of species ids. Does not check the pool
 * against a card size — `generateCard` → `validatePool` is the single gate for
 * that, so UI code can show the same error the generator would throw.
 */
export function buildPool(
  catalog: Catalog,
  scope: CardScope,
  options: BuildPoolOptions = {},
): number[] {
  const known = new Set(catalog.fish.map((species) => species.id));

  if (scope === 'global') return globalPool(catalog);

  if (scope === 'map') {
    const mapId = options.mapId;
    if (!isId(mapId)) {
      throw new CatalogError('MAP_NOT_FOUND', 'Map scope needs a map id.');
    }
    const map = findMap(catalog, mapId);
    if (!map) {
      throw new CatalogError('MAP_NOT_FOUND', `Map ${mapId} is not in the catalog.`);
    }
    return knownUnique(map.fishIds, known);
  }

  const speciesIds = options.speciesIds;
  if (!speciesIds) {
    throw new CatalogError('CUSTOM_POOL_REQUIRED', 'Custom scope needs a list of species ids.');
  }
  for (const id of speciesIds) {
    if (!known.has(id)) {
      throw new CatalogError('UNKNOWN_SPECIES', `Species ${String(id)} is not in the catalog.`);
    }
  }
  // Duplicates are intentionally passed through: validatePool reports them.
  return speciesIds.slice();
}
