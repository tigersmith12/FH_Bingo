/**
 * Core domain types for FH_Bingo. Terminology follows project.md §9:
 * catch sources write marks; cards are generated from a species pool with a
 * seeded RNG so a card is reproducible from its seed + settings.
 */

/** Which species pool a card is drawn from. */
export type CardScope = 'map' | 'global' | 'custom';

/** `line` = any row/column/diagonal; `blackout` = every square daubed. */
export type WinMode = 'line' | 'blackout';

/** One species from the factual catalog (`public/data/catalog.json` → `fish[]`). */
export interface Species {
  /** FisherHUB encyclopedia id (the id used by `maps[].fishIds`). */
  id: number;
  /** In-game texture id (`Textures/Fish/<gameId>.png`); null when unmapped. */
  gameId: number | null;
  /** Scientific name; null when the source has none (e.g. id 354 "Krokodus"). */
  latinName: string | null;
}

/** One fishing map (`public/data/catalog.json` → `maps[]`). */
export interface MapInfo {
  /** FisherHUB map id. */
  id: number;
  /** In-game map id; null for maps with no game mapping (siteIds 22 and 24). */
  gameId: number | null;
  /** Species that can be caught here (FisherHUB encyclopedia ids). */
  fishIds: number[];
}

/** The committed factual catalog, already validated at the boundary. */
export interface Catalog {
  catalogVersion: number;
  fish: Species[];
  maps: MapInfo[];
}

/** A single square on a card. */
export interface CardCell {
  /** Catalog species id; `null` for the FREE centre square. */
  speciesId: number | null;
  /** True only for the FREE centre square of odd-sized cards. */
  free: boolean;
  /** The player's mark. FREE squares count as daubed regardless of this flag. */
  marked: boolean;
  /** Optional fish size variant (0 = Tiny .. 4 = Trophy). */
  sizeVariant?: number;
}

export interface CardSettings {
  /** Side length; 3–9 (standard is 5). Odd sizes get a FREE centre. */
  size: number;
  scope: CardScope;
  /** Map id for `map` scope; null for `global` and `custom`. */
  poolId: number | null;
  winModes: WinMode[];
}

/** Immutable result of card generation; marks are the only mutable part. */
export interface Card {
  /** Serialized-shape version, for localStorage migration. */
  version: 1;
  /** Seed the card was generated from (uint32). */
  seed: number;
  settings: CardSettings;
  /** Row-major, exactly `size * size` entries. */
  cells: CardCell[];
  /** Snapshot of the species pool the cells were drawn from. */
  pool: number[];
}
