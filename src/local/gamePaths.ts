/**
 * Where FH_Bingo looks inside a user-picked Fisher Online install.
 * Contract defined by the project owner (2026-12-02) — see docs/LOCAL-FILES.md.
 *
 * All paths are game-root-relative, '/'-separated strings ('' is the game
 * root). That is the shape both browser folder APIs produce
 * (FileSystemDirectoryHandle names and webkitRelativePath), and it keeps this
 * module free of DOM or Node APIs so it can be unit-tested directly.
 */

/** Game folder inside the install root, then the streaming assets folder. */
export const DATA_SUBPATH = 'theFisher_Data/StreamingAssets';
export const LOCALIZATION_SUBPATH = `${DATA_SUBPATH}/Localization`;
export const TEXTURES_SUBPATH = `${DATA_SUBPATH}/Textures`;
export const FISH_TEXTURES_SUBPATH = `${TEXTURES_SUBPATH}/Fish`;
export const MAP_TEXTURES_SUBPATH = `${TEXTURES_SUBPATH}/Bases`;

/** Files read from the chosen `Localization/<Language>/` folder. */
export const FISH_LANG_FILE = 'fishLang.txt';
export const MAPS_LANG_FILE = 'maps.txt';
export const LANG_INFO_FILE = '_LANGINFO.xml';
export const LOCALIZATION_FILES = [FISH_LANG_FILE, MAPS_LANG_FILE, LANG_INFO_FILE] as const;
export type LocalFileName = (typeof LOCALIZATION_FILES)[number];

/** A language folder must hold both text files to be offered; _LANGINFO.xml is read when present. */
export const REQUIRED_LANGUAGE_FILES: readonly LocalFileName[] = [FISH_LANG_FILE, MAPS_LANG_FILE];

/** Owner's install, for docs/tests only — every user picks their own root. */
export const OWNER_GAME_ROOT_WINDOWS = 'E:\\SteamLibrary\\steamapps\\steamapps\\common\\theFisher Online';

export interface GamePaths {
  /** Game root, always '' for root-relative paths. */
  root: string;
  data: string;
  localization: string;
  textures: string;
  fishTextures: string;
  mapTextures: string;
}

/** Joins game-relative segments, ignoring empty parts and duplicate slashes. */
export function joinGamePath(...segments: readonly string[]): string {
  return segments
    .flatMap((segment) => segment.split('/'))
    .filter((part) => part.length > 0)
    .join('/');
}

/** Last path segment (file or directory name). */
export function baseName(path: string): string {
  const parts = path.split('/').filter((part) => part.length > 0);
  return parts[parts.length - 1] ?? '';
}

export function gamePaths(): GamePaths {
  return {
    root: '',
    data: DATA_SUBPATH,
    localization: LOCALIZATION_SUBPATH,
    textures: TEXTURES_SUBPATH,
    fishTextures: FISH_TEXTURES_SUBPATH,
    mapTextures: MAP_TEXTURES_SUBPATH,
  };
}

/** `theFisher_Data/StreamingAssets/Localization/<language>` */
export function languageDir(paths: GamePaths, language: string): string {
  return joinGamePath(paths.localization, language);
}

/** Paths of the three localization files for a language. */
export function languageFiles(
  paths: GamePaths,
  language: string,
): Record<LocalFileName, string> {
  const dir = languageDir(paths, language);
  return {
    [FISH_LANG_FILE]: joinGamePath(dir, FISH_LANG_FILE),
    [MAPS_LANG_FILE]: joinGamePath(dir, MAPS_LANG_FILE),
    [LANG_INFO_FILE]: joinGamePath(dir, LANG_INFO_FILE),
  };
}

/** `Textures/Fish/<gameId>.png`, or the `<gameId>_<variant>.png` alternate art. */
export function fishTexturePath(paths: GamePaths, gameId: number, variant?: number): string {
  const name = variant === undefined ? `${gameId}.png` : `${gameId}_${variant}.png`;
  return joinGamePath(paths.fishTextures, name);
}

/** `Textures/Bases/<gameId>.png` */
export function mapTexturePath(paths: GamePaths, gameId: number): string {
  return joinGamePath(paths.mapTextures, `${gameId}.png`);
}

export interface FishTextureName {
  gameId: number;
  /** 0..4 for `<gameId>_<n>.png` variant art; 0 is smallest and 4 is largest. Undefined for the base `<gameId>.png`. */
  variant?: number;
}

/**
 * Parses the game's own fish texture names. Mirrors the sync script's
 * `^(-?\d+)(?:_(\d+))?\.png$` so both tools agree on what is a fish texture.
 */
export function parseFishTextureName(name: string): FishTextureName | null {
  const match = /^(-?\d+)(?:_(\d+))?\.png$/i.exec(name);
  if (!match) return null;
  const gameId = Number(match[1]);
  const variant = match[2] === undefined ? undefined : Number(match[2]);
  return Number.isSafeInteger(gameId) && (variant === undefined || Number.isSafeInteger(variant))
    ? { gameId, variant }
    : null;
}

/** True when the folder holds everything the app reads — i.e. it is a game install. */
export function isGameInstallLayout(dirs: readonly string[]): boolean {
  const names = new Set(dirs.map((dir) => dir.toLowerCase()));
  return names.has('thefisher_data');
}
