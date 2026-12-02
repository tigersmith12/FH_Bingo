/**
 * Minimal read-only view of a user-picked game folder, so discovery and loading
 * logic can be written once and tested without a browser. Two real adapters
 * are planned around it (see docs/LOCAL-FILES.md):
 *
 *   - `handleToLocalFs`     — File System Access API (Chrome/Edge): one pick of the game root.
 *   - `fileListsToLocalFs`  — folder <input> fallback (Firefox): pick Localization,
 *     Textures/Fish and Textures/Bases separately; each list is mounted at its subpath.
 *
 * Paths are game-root-relative, '/'-separated ('' = root). Names are matched
 * exactly (case-sensitive) in every adapter so behaviour never depends on the OS.
 */
import {
  FISH_LANG_FILE,
  FISH_TEXTURES_SUBPATH,
  LANG_INFO_FILE,
  LOCALIZATION_SUBPATH,
  MAPS_LANG_FILE,
  MAP_TEXTURES_SUBPATH,
  REQUIRED_LANGUAGE_FILES,
  type GamePaths,
  type LocalFileName,
  languageDir,
  languageFiles,
} from './gamePaths.ts';

export type LocalFsErrorCode =
  | 'NOT_FOUND'
  | 'NOT_A_DIRECTORY'
  | 'NOT_A_FILE'
  | 'NOT_A_GAME_INSTALL'
  | 'UNSUPPORTED'
  | 'PICK_CANCELLED'
  | 'PICK_FAILED'
  | 'READ_FAILED';

export class LocalFsError extends Error {
  readonly code: LocalFsErrorCode;

  constructor(code: LocalFsErrorCode, message: string) {
    super(message);
    this.name = 'LocalFsError';
    this.code = code;
  }
}

export interface LocalFs {
  /** Subdirectory names directly under `dir` ('' = game root). */
  listDirs(dir: string): Promise<string[]>;
  /** File names directly under `dir`. */
  listFiles(dir: string): Promise<string[]>;
  /** True when `path` is an existing file. */
  isFile(path: string): Promise<boolean>;
  /** Decodes a text file as UTF-8. */
  readText(path: string): Promise<string>;
  /** Object URL for an image; the caller revokes it with `URL.revokeObjectURL`. */
  readFileUrl(path: string): Promise<string>;
}

function normalize(path: string): string {
  return path.split('/').filter((part) => part.length > 0).join('/');
}

/**
 * In-memory implementation: `{ 'theFisher_Data/StreamingAssets/Localization/English/fishLang.txt': '…' }`.
 * Used by tests and as the index behind `fileListsToLocalFs`.
 */
export class MemoryLocalFs implements LocalFs {
  private readonly files: Map<string, string | Blob>;
  /** Every ancestor folder of every file (the root '' is implicit). */
  private readonly dirs: Set<string>;

  constructor(files: Record<string, string | Blob> = {}) {
    this.files = new Map(
      Object.entries(files).map(([path, body]) => [normalize(path), body] as const),
    );
    this.dirs = new Set();
    for (const path of this.files.keys()) {
      const parts = path.split('/');
      parts.pop();
      while (parts.length > 0) {
        this.dirs.add(parts.join('/'));
        parts.pop();
      }
    }
  }

  private assertDir(dir: string): void {
    if (dir !== '' && !this.dirs.has(dir)) {
      throw new LocalFsError('NOT_A_DIRECTORY', `No such folder: ${dir}`);
    }
  }

  async listDirs(dir: string): Promise<string[]> {
    const key = normalize(dir);
    this.assertDir(key);
    const prefix = key === '' ? '' : `${key}/`;
    const names = new Set<string>();
    for (const known of this.dirs) {
      if (known !== key && known.startsWith(prefix)) names.add(known.slice(prefix.length).split('/')[0] as string);
    }
    return [...names].sort();
  }

  async listFiles(dir: string): Promise<string[]> {
    const key = normalize(dir);
    this.assertDir(key);
    const names: string[] = [];
    for (const path of this.files.keys()) {
      const parts = path.split('/');
      const name = parts.pop() as string;
      if (parts.join('/') === key) names.push(name);
    }
    return names.sort();
  }

  async isFile(path: string): Promise<boolean> {
    return this.files.has(normalize(path));
  }

  async readText(path: string): Promise<string> {
    const body = this.files.get(normalize(path));
    if (body === undefined) throw new LocalFsError('NOT_FOUND', `No such file: ${normalize(path)}`);
    return typeof body === 'string' ? body : body.text();
  }

  async readFileUrl(path: string): Promise<string> {
    const body = this.files.get(normalize(path));
    if (body === undefined) throw new LocalFsError('NOT_FOUND', `No such file: ${normalize(path)}`);
    return URL.createObjectURL(typeof body === 'string' ? new Blob([body]) : body);
  }
}

/** One file from a folder <input>: its path inside the picked folder and the File itself. */
export interface PickedFile {
  /** webkitRelativePath without the picked folder's own name; '' for a single-file pick. */
  relativePath: string;
  file: Blob;
}

export interface MountedFileList {
  /** Game-relative folder this pick stands for, e.g. `theFisher_Data/StreamingAssets/Textures/Fish`. */
  subpath: string;
  files: readonly PickedFile[];
}

/** Mount points for the folder-input fallback, in the order the UI asks for them. */
export const FALLBACK_MOUNTS: readonly { subpath: string; label: string }[] = [
  { subpath: LOCALIZATION_SUBPATH, label: 'StreamingAssets/Localization' },
  { subpath: FISH_TEXTURES_SUBPATH, label: 'StreamingAssets/Textures/Fish' },
  { subpath: MAP_TEXTURES_SUBPATH, label: 'StreamingAssets/Textures/Bases' },
];

/** Indexes folder-input picks into one LocalFs rooted at the game folder. */
export function fileListsToLocalFs(mounts: readonly MountedFileList[]): LocalFs {
  const files: Record<string, Blob> = {};
  for (const mount of mounts) {
    for (const entry of mount.files) {
      const path = normalize(`${mount.subpath}/${entry.relativePath}`);
      if (path.length > 0) files[path] = entry.file;
    }
  }
  return new MemoryLocalFs(files);
}

/** Thin adapter over a File System Access API directory handle for the game root. */
export function handleToLocalFs(root: FileSystemDirectoryHandle): LocalFs {
  // Directory handles are stable; caching them avoids re-walking the path from
  // the root for every file (the gallery reads ~300 textures).
  const dirCache = new Map<string, Promise<FileSystemDirectoryHandle>>();

  function dirHandle(path: string): Promise<FileSystemDirectoryHandle> {
    const key = normalize(path);
    const cached = dirCache.get(key);
    if (cached) return cached;
    const parts = key.split('/').filter((p) => p.length > 0);
    const walked = parts.reduce<Promise<FileSystemDirectoryHandle>>(
      (parent, part) =>
        parent.then((handle) =>
          handle.getDirectoryHandle(part).catch(() => {
            throw new LocalFsError('NOT_A_DIRECTORY', `No such folder: ${key}`);
          }),
        ),
      Promise.resolve(root),
    );
    dirCache.set(key, walked);
    walked.catch(() => dirCache.delete(key)); // do not cache failures
    return walked;
  }

  async function fileHandle(path: string): Promise<FileSystemFileHandle> {
    const key = normalize(path);
    const parts = key.split('/');
    const name = parts.pop();
    if (!name) throw new LocalFsError('NOT_A_FILE', 'Empty file path.');
    const dir = await dirHandle(parts.join('/'));
    try {
      return await dir.getFileHandle(name);
    } catch {
      throw new LocalFsError('NOT_FOUND', `No such file: ${key}`);
    }
  }

  return {
    async listDirs(path) {
      const handle = await dirHandle(path);
      const names: string[] = [];
      for await (const entry of handle.values()) {
        if (entry.kind === 'directory') names.push(entry.name);
      }
      return names.sort();
    },
    async listFiles(path) {
      const handle = await dirHandle(path);
      const names: string[] = [];
      for await (const entry of handle.values()) {
        if (entry.kind === 'file') names.push(entry.name);
      }
      return names.sort();
    },
    async isFile(path) {
      try {
        await fileHandle(path);
        return true;
      } catch {
        return false;
      }
    },
    async readText(path) {
      const handle = await fileHandle(path);
      try {
        return await (await handle.getFile()).text();
      } catch (cause) {
        throw new LocalFsError('READ_FAILED', `Could not read ${normalize(path)}: ${String(cause)}`);
      }
    },
    async readFileUrl(path) {
      const handle = await fileHandle(path);
      return URL.createObjectURL(await handle.getFile());
    },
  };
}

/**
 * Languages offered for a game folder: every subfolder of `Localization` that
 * holds the required text files. Names are not hard-coded — the owner's install
 * has `English`, `Russian`, `German`; another install may differ.
 */
export async function discoverLanguages(fs: LocalFs, paths: GamePaths): Promise<string[]> {
  const dirs = await fs.listDirs(paths.localization);
  const languages: string[] = [];
  for (const dir of dirs) {
    const files = new Set(await fs.listFiles(languageDir(paths, dir)));
    if (REQUIRED_LANGUAGE_FILES.every((name) => files.has(name))) languages.push(dir);
  }
  return languages.sort();
}

export interface LanguageFiles {
  [FISH_LANG_FILE]: string;
  [MAPS_LANG_FILE]: string;
  /** Present on the owner's install; null when a language folder has none. */
  [LANG_INFO_FILE]: string | null;
}

/**
 * Reads the localization files of one language. The two text files are required
 * (NOT_FOUND otherwise); `_LANGINFO.xml` is optional. No fallback to another
 * language — the chosen folder is the single source (owner decision).
 */
export async function loadLanguageFiles(
  fs: LocalFs,
  paths: GamePaths,
  language: string,
): Promise<LanguageFiles> {
  const files = languageFiles(paths, language);
  for (const name of REQUIRED_LANGUAGE_FILES) {
    if (!(await fs.isFile(files[name]))) {
      throw new LocalFsError('NOT_FOUND', `Language "${language}" is missing ${name}.`);
    }
  }
  const langInfoPath = files[LANG_INFO_FILE];
  return {
    [FISH_LANG_FILE]: await fs.readText(files[FISH_LANG_FILE]),
    [MAPS_LANG_FILE]: await fs.readText(files[MAPS_LANG_FILE]),
    [LANG_INFO_FILE]: (await fs.isFile(langInfoPath)) ? await fs.readText(langInfoPath) : null,
  };
}

export type { LocalFileName };

/**
 * True when the picked folder is a Fisher Online install: it contains
 * `theFisher_Data` (case-insensitive, as Windows paths are) and that data folder
 * has the `Localization` and `Textures` folders the app reads. Throws
 * `NOT_A_GAME_INSTALL` with a hint otherwise — before anything is loaded.
 */
export async function verifyGameLayout(fs: LocalFs, paths: GamePaths): Promise<void> {
  const hint = 'Pick the folder that contains theFisher_Data, e.g. …\\steamapps\\common\\theFisher Online.';
  const rootDirs = await fs.listDirs('');
  if (rootDirs.length === 0) {
    throw new LocalFsError('NOT_A_GAME_INSTALL', `The picked folder is empty. ${hint}`);
  }
  if (!rootDirs.some((dir) => dir.toLowerCase() === 'thefisher_data')) {
    throw new LocalFsError('NOT_A_GAME_INSTALL', `No theFisher_Data folder found. ${hint}`);
  }
  for (const dir of [paths.localization, paths.textures]) {
    try {
      await fs.listDirs(dir);
    } catch {
      throw new LocalFsError(
        'NOT_A_GAME_INSTALL',
        `This install has no ${dir.split('/').pop()} folder under theFisher_Data/StreamingAssets — is it a complete Fisher Online install?`,
      );
    }
  }
}

/** How many of the catalog's game ids have a texture in the picked install. */
export interface TextureCoverage {
  fish: { found: number; total: number };
  maps: { found: number; total: number };
}

/** File names in a texture folder; a folder that does not exist counts as empty. */
async function listFilesOrEmpty(fs: LocalFs, dir: string): Promise<Set<string>> {
  try {
    return new Set(await fs.listFiles(dir));
  } catch (error) {
    if (error instanceof LocalFsError && error.code === 'NOT_A_DIRECTORY') return new Set();
    throw error;
  }
}

export async function textureCoverage(
  fs: LocalFs,
  paths: GamePaths,
  catalog: { fish: readonly { gameId: number | null }[]; maps: readonly { gameId: number | null }[] },
): Promise<TextureCoverage> {
  const fishFiles = await listFilesOrEmpty(fs, paths.fishTextures);
  const mapFiles = await listFilesOrEmpty(fs, paths.mapTextures);
  const count = (ids: (number | null)[], files: Set<string>) => {
    const wanted = ids.filter((id): id is number => id !== null);
    return { found: wanted.filter((id) => files.has(`${id}.png`)).length, total: wanted.length };
  };
  return {
    fish: count(catalog.fish.map((f) => f.gameId), fishFiles),
    maps: count(catalog.maps.map((m) => m.gameId), mapFiles),
  };
}
