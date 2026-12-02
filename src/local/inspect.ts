/**
 * "Inspect a picked game folder" — the shared logic behind the Game folder
 * panel and every page that needs names/textures (gallery, later the grid).
 * Pure with respect to React: takes a LocalFs, returns plain data or throws.
 */
import type { Catalog } from '../domain/types.ts';
import { gamePaths, type GamePaths } from './gamePaths.ts';
import {
  LocalFsError,
  discoverLanguages,
  loadLanguageFiles,
  textureCoverage,
  verifyGameLayout,
  type LocalFs,
  type TextureCoverage,
} from './localFs.ts';
import {
  describeLanguages,
  nameCoverage,
  parseLocalization,
  type LanguageOption,
  type LocalizationTables,
  type NameCoverage,
} from './localization.ts';

const PATHS: GamePaths = gamePaths();

export type NamesState =
  | { status: 'loading' }
  | { status: 'ready'; tables: LocalizationTables; coverage: NameCoverage | null }
  | { status: 'error'; message: string };

export interface GameFolder {
  fs: LocalFs;
  languages: LanguageOption[];
  /** Selected language folder name (the value persisted in settings). */
  language: string;
  textures: TextureCoverage | null;
}

export function describeError(error: unknown): string {
  if (error instanceof LocalFsError) return error.message;
  return error instanceof Error ? error.message : String(error);
}

/** Verify → discover languages (+ labels) → count textures. Throws (LocalFsError) on any problem. */
export async function inspectGameFolder(
  fs: LocalFs,
  catalog: Catalog | null,
  preferredLanguage: string | null,
): Promise<GameFolder> {
  await verifyGameLayout(fs, PATHS);
  const folders = await discoverLanguages(fs, PATHS);
  if (folders.length === 0) {
    throw new LocalFsError(
      'NOT_A_GAME_INSTALL',
      'No language folders with fishLang.txt and maps.txt were found under theFisher_Data/StreamingAssets/Localization.',
    );
  }
  const languages = await describeLanguages(fs, PATHS, folders);
  const preferred = languages.find((option) => option.folder === preferredLanguage);
  const language = (preferred ?? languages[0])?.folder ?? '';
  const textures = catalog ? await textureCoverage(fs, PATHS, catalog) : null;
  return { fs, languages, language, textures };
}

/** Reads and parses the three files of the chosen language; never another language. */
export async function loadNamesFor(fs: LocalFs, language: string, catalog: Catalog | null): Promise<NamesState> {
  try {
    const files = await loadLanguageFiles(fs, PATHS, language);
    const { tables } = parseLocalization(files);
    return { status: 'ready', tables, coverage: catalog ? nameCoverage(tables, catalog) : null };
  } catch (error) {
    return { status: 'error', message: describeError(error) };
  }
}
