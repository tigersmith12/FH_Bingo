/**
 * Parsers for the game's own localization files.
 *
 * Format verified against the owner's install (2026-12-02, three languages) —
 * see docs/LOCAL-FILES.md:
 *
 *   fishLang.txt   INI-style, UTF-8 (no BOM), CRLF. Sections [MISC] [MESSAGES]
 *                  [TYPES] [SMALLFISHES] [FISHES]. Inside [FISHES]:
 *                  `<gameId>_Name=<common name>` and `<gameId>_Latn=<Latin name>`.
 *                  Real files also contain: duplicate keys (identical values, or an
 *                  empty followed by a filled value), spaces around `=`, trailing
 *                  spaces, empty values, negative ids (`-1_Name`), other suffixes
 *                  (`_Sex`, `_NameSmall`), `//` comments and `----` separators.
 *   maps.txt       `[MAP_NAMES]` with `<mapGameId>_Name=<name>`.
 *   _LANGINFO.xml  <langinfo><lang full="English" stname="english" short="EN" …/></langinfo>
 *
 * Rules: entries are `<positive id>_(Name|Latn)` (fish) / `<positive id>_Name` (maps),
 * key and value are trimmed, empty values are skipped, and the LAST non-empty
 * value for a key wins — verified to reproduce every name of the committed
 * en/ru tables. Names are joined to the catalog by gameId.
 */
import type { Catalog, MapInfo, Species } from '../domain/types.ts';
import { LANG_INFO_FILE, languageFiles, type GamePaths } from './gamePaths.ts';
import type { LanguageFiles, LocalFs } from './localFs.ts';

/** Observed files are 25–35 KB; anything far larger is not a localization file. */
export const MAX_LOCALIZATION_CHARS = 2_000_000;

export type LocalizationErrorCode = 'FILE_TOO_LARGE' | 'MISSING_SECTION' | 'NO_ENTRIES';

export class LocalizationError extends Error {
  readonly code: LocalizationErrorCode;

  constructor(code: LocalizationErrorCode, message: string) {
    super(message);
    this.name = 'LocalizationError';
    this.code = code;
  }
}

export interface LanguageInfo {
  /** Display name from `_LANGINFO.xml`, e.g. "English", "Deutsch", "Русский". */
  full: string;
  short: string | null;
  stname: string | null;
  chatchannel: string | null;
  codepage: string | null;
}

export interface IniEntry {
  key: string;
  value: string;
}

/** Splits an INI-style text into sections (upper-cased names) of trimmed, non-empty key/values. */
export function parseIni(text: string): Map<string, IniEntry[]> {
  if (text.length > MAX_LOCALIZATION_CHARS) {
    throw new LocalizationError(
      'FILE_TOO_LARGE',
      `Localization file has ${text.length} characters (limit ${MAX_LOCALIZATION_CHARS}).`,
    );
  }
  const sections = new Map<string, IniEntry[]>();
  let current = '';
  const lines = text.replace(/^\uFEFF/, '').split(/\r\n|\n|\r/);
  for (const rawLine of lines) {
    const line = rawLine.trim();
    if (line.length === 0 || line.startsWith('//') || line.startsWith(';') || line.startsWith('#')) continue;

    const header = /^\[([^\]]+)\]$/.exec(line);
    if (header) {
      current = (header[1] as string).trim().toUpperCase();
      if (!sections.has(current)) sections.set(current, []);
      continue;
    }

    const equals = line.indexOf('=');
    if (equals <= 0) continue; // separator lines like "------", or a line without a key
    const key = line.slice(0, equals).trim();
    const value = line.slice(equals + 1).trim();
    if (key.length === 0 || value.length === 0) continue;

    const entries = sections.get(current) ?? [];
    entries.push({ key, value });
    sections.set(current, entries);
  }
  return sections;
}

const FISH_KEY = /^(\d+)_(name|latn)$/i;
const MAP_KEY = /^(\d+)_name$/i;

function sectionOrThrow(sections: Map<string, IniEntry[]>, name: string, file: string): IniEntry[] {
  const entries = sections.get(name);
  if (!entries) {
    throw new LocalizationError('MISSING_SECTION', `${file} has no [${name}] section.`);
  }
  return entries;
}

function positiveId(digits: string): number | null {
  const id = Number(digits);
  return Number.isSafeInteger(id) && id > 0 ? id : null;
}

export interface FishLangTables {
  /** gameId → common name (last non-empty wins). */
  fishNames: Map<number, string>;
  /** gameId → Latin name from `<id>_Latn`. */
  fishLatin: Map<number, string>;
  /** Entries in [FISHES] that are not `<id>_Name` / `<id>_Latn` (e.g. `_Sex`, `_NameSmall`, id 0, negative ids). */
  ignoredEntries: number;
}

export function parseFishLang(text: string): FishLangTables {
  const entries = sectionOrThrow(parseIni(text), 'FISHES', 'fishLang.txt');
  const fishNames = new Map<number, string>();
  const fishLatin = new Map<number, string>();
  let ignoredEntries = 0;
  for (const entry of entries) {
    const match = FISH_KEY.exec(entry.key);
    const id = match ? positiveId(match[1] as string) : null;
    if (!match || id === null) {
      ignoredEntries += 1;
      continue;
    }
    if ((match[2] as string).toLowerCase() === 'name') fishNames.set(id, entry.value);
    else fishLatin.set(id, entry.value);
  }
  if (fishNames.size === 0) {
    throw new LocalizationError('NO_ENTRIES', 'fishLang.txt has no `<id>_Name` entries in [FISHES].');
  }
  return { fishNames, fishLatin, ignoredEntries };
}

export interface MapNamesTables {
  /** map gameId → name (last non-empty wins). */
  mapNames: Map<number, string>;
  ignoredEntries: number;
}

export function parseMapNames(text: string): MapNamesTables {
  const entries = sectionOrThrow(parseIni(text), 'MAP_NAMES', 'maps.txt');
  const mapNames = new Map<number, string>();
  let ignoredEntries = 0;
  for (const entry of entries) {
    const match = MAP_KEY.exec(entry.key);
    const id = match ? positiveId(match[1] as string) : null;
    if (!match || id === null) {
      ignoredEntries += 1;
      continue;
    }
    mapNames.set(id, entry.value);
  }
  if (mapNames.size === 0) {
    throw new LocalizationError('NO_ENTRIES', 'maps.txt has no `<id>_Name` entries in [MAP_NAMES].');
  }
  return { mapNames, ignoredEntries };
}

/** Attributes of the single <lang> element, via DOMParser in the browser or a strict regex otherwise. */
function langAttributes(xml: string): Map<string, string> | null {
  if (typeof DOMParser !== 'undefined') {
    const document = new DOMParser().parseFromString(xml, 'text/xml');
    const element = document.getElementsByTagName('lang')[0];
    if (!element) return null;
    return new Map(Array.from(element.attributes, (attr) => [attr.name.toLowerCase(), attr.value] as const));
  }
  const openTag = /<lang\s+([^>]*?)\/?>/i.exec(xml);
  if (!openTag) return null;
  const attributes = new Map<string, string>();
  for (const match of (openTag[1] as string).matchAll(/([A-Za-z_][\w.-]*)\s*=\s*(?:"([^"]*)"|'([^']*)')/g)) {
    attributes.set((match[1] as string).toLowerCase(), match[2] ?? match[3] ?? '');
  }
  return attributes.size > 0 ? attributes : null;
}

/** `_LANGINFO.xml` → display info; null when absent or not understood (folder name is used then). */
export function parseLangInfo(xml: string | null): LanguageInfo | null {
  if (!xml) return null;
  if (xml.length > MAX_LOCALIZATION_CHARS) return null;
  const attrs = langAttributes(xml);
  const full = attrs?.get('full');
  if (!attrs || !full) return null;
  return {
    full,
    short: attrs.get('short') ?? null,
    stname: attrs.get('stname') ?? null,
    chatchannel: attrs.get('chatchannel') ?? null,
    codepage: attrs.get('codepage') ?? null,
  };
}

export interface LocalizationTables {
  fishNames: ReadonlyMap<number, string>;
  fishLatin: ReadonlyMap<number, string>;
  mapNames: ReadonlyMap<number, string>;
  /** Entries skipped inside the wanted sections (other suffixes, id 0, negative ids). */
  ignoredEntries: number;
}

/** Parses the three files of one language folder. `_LANGINFO.xml` may be null. */
export function parseLocalization(files: LanguageFiles): { tables: LocalizationTables; language: LanguageInfo | null } {
  const fish = parseFishLang(files['fishLang.txt']);
  const maps = parseMapNames(files['maps.txt']);
  return {
    tables: {
      fishNames: fish.fishNames,
      fishLatin: fish.fishLatin,
      mapNames: maps.mapNames,
      ignoredEntries: fish.ignoredEntries + maps.ignoredEntries,
    },
    language: parseLangInfo(files['_LANGINFO.xml']),
  };
}

/**
 * Display name for a species: the game's name in the chosen language; when the
 * file has none, the catalog's Latin name; never another language.
 */
export function resolveFishName(tables: LocalizationTables, fish: Species): string {
  const named = fish.gameId !== null ? tables.fishNames.get(fish.gameId) : undefined;
  if (named !== undefined) return named;
  if (fish.latinName && fish.latinName.toLowerCase() !== 'unknown') return fish.latinName;
  const latin = fish.gameId !== null ? tables.fishLatin.get(fish.gameId) : undefined;
  return latin ?? `Fish #${fish.id}`;
}

export function resolveMapName(tables: LocalizationTables, map: MapInfo): string {
  const named = map.gameId !== null ? tables.mapNames.get(map.gameId) : undefined;
  return named ?? `Map #${map.id}`;
}

export interface NameCoverage {
  fish: { named: number; total: number };
  maps: { named: number; total: number };
}

/** How many catalog entries have a real name from the files (not the Latin/id fallback). */
export function nameCoverage(tables: LocalizationTables, catalog: Catalog): NameCoverage {
  const fishNamed = catalog.fish.filter((fish) => fish.gameId !== null && tables.fishNames.has(fish.gameId)).length;
  const mapsNamed = catalog.maps.filter((map) => map.gameId !== null && tables.mapNames.has(map.gameId)).length;
  return {
    fish: { named: fishNamed, total: catalog.fish.length },
    maps: { named: mapsNamed, total: catalog.maps.length },
  };
}

/** A discovered language folder with the best display label available. */
export interface LanguageOption {
  /** Folder name under Localization — the value stored in settings. */
  folder: string;
  info: LanguageInfo | null;
  /** e.g. "Deutsch (DE)"; the folder name when `_LANGINFO.xml` is missing or unreadable. */
  label: string;
  short: string | null;
}

/** Reads `_LANGINFO.xml` of every discovered folder (missing/unreadable → folder name label). */
export async function describeLanguages(
  fs: LocalFs,
  paths: GamePaths,
  folders: readonly string[],
): Promise<LanguageOption[]> {
  const options: LanguageOption[] = [];
  for (const folder of folders) {
    let info: LanguageInfo | null = null;
    const path = languageFiles(paths, folder)[LANG_INFO_FILE];
    try {
      if (await fs.isFile(path)) info = parseLangInfo(await fs.readText(path));
    } catch {
      info = null;
    }
    options.push({
      folder,
      info,
      short: info?.short ?? null,
      label: info ? (info.short ? `${info.full} (${info.short})` : info.full) : folder,
    });
  }
  return options;
}
