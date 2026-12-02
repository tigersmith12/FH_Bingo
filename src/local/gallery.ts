/**
 * What the asset test page shows: one entry per catalog fish and map with the
 * display name (chosen language), Latin name, ids and the texture path inside
 * the user's install. Pure — no I/O — so it is unit-tested directly.
 */
import type { Catalog } from '../domain/types.ts';
import { fishTexturePath, mapTexturePath, type GamePaths } from './gamePaths.ts';
import { resolveFishName, resolveMapName, type LocalizationTables } from './localization.ts';

export interface GalleryItem {
  kind: 'fish' | 'map';
  /** FisherHUB site id. */
  id: number;
  /** In-game id (texture/name key); null when the entry has no game mapping. */
  gameId: number | null;
  name: string;
  latin: string | null;
  /** Texture path inside the install, or null when there is no game mapping. */
  texturePath: string | null;
}

export interface GalleryItems {
  fish: GalleryItem[];
  maps: GalleryItem[];
}

export function buildGalleryItems(
  catalog: Catalog,
  tables: LocalizationTables | null,
  paths: GamePaths,
): GalleryItems {
  const empty: LocalizationTables = { fishNames: new Map(), fishLatin: new Map(), mapNames: new Map(), ignoredEntries: 0 };
  const t = tables ?? empty;

  const fish = catalog.fish.map<GalleryItem>((species) => {
    const latin =
      species.latinName && species.latinName.toLowerCase() !== 'unknown'
        ? species.latinName
        : (species.gameId !== null ? (t.fishLatin.get(species.gameId) ?? null) : null);
    return {
      kind: 'fish',
      id: species.id,
      gameId: species.gameId,
      name: resolveFishName(t, species),
      latin,
      texturePath: species.gameId !== null ? fishTexturePath(paths, species.gameId) : null,
    };
  });

  const maps = catalog.maps.map<GalleryItem>((map) => ({
    kind: 'map',
    id: map.id,
    gameId: map.gameId,
    name: resolveMapName(t, map),
    latin: null,
    texturePath: map.gameId !== null ? mapTexturePath(paths, map.gameId) : null,
  }));

  return { fish, maps };
}
