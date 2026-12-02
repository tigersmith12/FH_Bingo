import { useRef, useState } from 'react';
import type { Catalog } from '../domain/types.ts';
import { gamePaths } from '../local/gamePaths.ts';
import {
  FALLBACK_MOUNTS,
  LocalFsError,
  discoverLanguages,
  loadLanguageFiles,
  textureCoverage,
  verifyGameLayout,
  type LocalFs,
  type MountedFileList,
  type TextureCoverage,
} from '../local/localFs.ts';
import {
  describeLanguages,
  nameCoverage,
  parseLocalization,
  type LanguageOption,
  type LocalizationTables,
  type NameCoverage,
} from '../local/localization.ts';
import { mountFromInput, mountsToLocalFs, pickGameFolder, supportsDirectoryPicker } from '../local/picker.ts';
import { SETTINGS_KEYS, browserStorage, readSetting, writeSetting } from '../state/settings.ts';

const PATHS = gamePaths();

type NamesState =
  | { status: 'loading' }
  | { status: 'ready'; tables: LocalizationTables; coverage: NameCoverage | null }
  | { status: 'error'; message: string };

interface Ready {
  fs: LocalFs;
  languages: LanguageOption[];
  language: string;
  textures: TextureCoverage | null;
  names: NamesState;
}

type Status = { state: 'idle' } | { state: 'picking' } | { state: 'error'; message: string } | { state: 'ready'; ready: Ready };

interface Props {
  catalog: Catalog | null;
  /** Called whenever names for the chosen language are (re)loaded — the grid will consume these. */
  onNamesLoaded?: (ready: Ready) => void;
}

function describeError(error: unknown): string {
  if (error instanceof LocalFsError) return error.message;
  return error instanceof Error ? error.message : String(error);
}

/** Verify → discover languages (+ labels) → count textures. Throws on any problem. */
async function inspect(fs: LocalFs, catalog: Catalog | null): Promise<Ready> {
  await verifyGameLayout(fs, PATHS);
  const folders = await discoverLanguages(fs, PATHS);
  if (folders.length === 0) {
    throw new LocalFsError(
      'NOT_A_GAME_INSTALL',
      'No language folders with fishLang.txt and maps.txt were found under theFisher_Data/StreamingAssets/Localization.',
    );
  }
  const languages = await describeLanguages(fs, PATHS, folders);
  const preferred = readSetting(browserStorage(), SETTINGS_KEYS.gameLanguage);
  const language =
    preferred && languages.some((option) => option.folder === preferred)
      ? preferred
      : (languages[0]?.folder ?? '');
  const textures = catalog ? await textureCoverage(fs, PATHS, catalog) : null;
  return { fs, languages, language, textures, names: { status: 'loading' } };
}

/** Reads and parses the three files of the chosen language; never another language. */
async function loadNames(fs: LocalFs, language: string, catalog: Catalog | null): Promise<NamesState> {
  try {
    const files = await loadLanguageFiles(fs, PATHS, language);
    const { tables } = parseLocalization(files);
    return { status: 'ready', tables, coverage: catalog ? nameCoverage(tables, catalog) : null };
  } catch (error) {
    return { status: 'error', message: describeError(error) };
  }
}

export function GameFolderPanel({ catalog, onNamesLoaded }: Props) {
  const [status, setStatus] = useState<Status>({ state: 'idle' });
  const [canPick] = useState(() => supportsDirectoryPicker());
  const fallbackMounts = useRef<(MountedFileList | null)[]>(FALLBACK_MOUNTS.map(() => null));
  const [fallbackCount, setFallbackCount] = useState(0);

  async function loadNamesInto(ready: Ready): Promise<void> {
    const names = await loadNames(ready.fs, ready.language, catalog);
    const next: Ready = { ...ready, names };
    setStatus({ state: 'ready', ready: next });
    if (names.status === 'ready') onNamesLoaded?.(next);
  }

  async function inspectAndSet(fs: LocalFs): Promise<void> {
    setStatus({ state: 'picking' });
    try {
      const ready = await inspect(fs, catalog);
      setStatus({ state: 'ready', ready });
      await loadNamesInto(ready);
    } catch (error) {
      setStatus({ state: 'error', message: describeError(error) });
    }
  }

  function onPickClick(): void {
    pickGameFolder()
      .then(inspectAndSet)
      .catch((error: unknown) => {
        if (error instanceof LocalFsError && error.code === 'PICK_CANCELLED') {
          setStatus({ state: 'idle' });
          return;
        }
        setStatus({ state: 'error', message: describeError(error) });
      });
  }

  function onFallbackInput(subpath: string, index: number, files: FileList | null): void {
    fallbackMounts.current[index] = files && files.length > 0 ? mountFromInput(subpath, files) : null;
    const count = fallbackMounts.current.filter((mount) => mount !== null).length;
    setFallbackCount(count);
    if (count === FALLBACK_MOUNTS.length) void inspectAndSet(mountsToLocalFs(fallbackMounts.current));
  }

  function onLanguageChange(language: string): void {
    writeSetting(browserStorage(), SETTINGS_KEYS.gameLanguage, language);
    if (status.state !== 'ready') return;
    const next: Ready = { ...status.ready, language, names: { status: 'loading' } };
    setStatus({ state: 'ready', ready: next });
    void loadNamesInto(next);
  }

  const ready = status.state === 'ready' ? status.ready : null;
  const names = ready?.names;
  const selected = ready?.languages.find((option) => option.folder === ready.language);

  return (
    <section className="card" aria-labelledby="game-folder-heading">
      <h2 id="game-folder-heading">Game folder</h2>
      <p className="hint">
        Fish and map names and pictures are read from your own Fisher Online install, right here in
        your browser. Nothing is uploaded or stored.
      </p>

      {canPick ? (
        <button type="button" className="btn" onClick={onPickClick} disabled={status.state === 'picking'}>
          {ready ? 'Change game folder…' : 'Pick game folder…'}
        </button>
      ) : (
        <div className="field">
          <p className="hint">
            This browser cannot pick a single folder, so pick these three folders from your install
            ({fallbackCount}/{FALLBACK_MOUNTS.length} picked):
          </p>
          {FALLBACK_MOUNTS.map((mount, index) => (
            <label key={mount.subpath} className="field">
              <span>{mount.label}</span>
              <input
                type="file"
                {...{ webkitdirectory: '', multiple: true }}
                onChange={(event) => onFallbackInput(mount.subpath, index, event.target.files)}
              />
            </label>
          ))}
        </div>
      )}

      {status.state === 'picking' && <p role="status">Reading your game folder…</p>}
      {status.state === 'error' && (
        <p className="error" role="alert">
          {status.message}
        </p>
      )}

      {ready && (
        <div className="status-block" role="status">
          <p className="ok">
            ✓ Fisher Online install found — {ready.languages.length} language{ready.languages.length === 1 ? '' : 's'}
          </p>
          <label className="field">
            <span>Language</span>
            <select value={ready.language} onChange={(event) => onLanguageChange(event.target.value)}>
              {ready.languages.map((option) => (
                <option key={option.folder} value={option.folder}>
                  {option.label}
                </option>
              ))}
            </select>
          </label>

          {ready.textures && (
            <p>
              Textures: fish {ready.textures.fish.found}/{ready.textures.fish.total} · maps{' '}
              {ready.textures.maps.found}/{ready.textures.maps.total}
              {(ready.textures.fish.found < ready.textures.fish.total ||
                ready.textures.maps.found < ready.textures.maps.total) &&
                ' — some textures are missing from this install'}
            </p>
          )}

          {names?.status === 'loading' && <p>Loading names ({selected?.label ?? ready.language})…</p>}
          {names?.status === 'error' && (
            <p className="error" role="alert">
              Could not read the {selected?.label ?? ready.language} files: {names.message}
            </p>
          )}
          {names?.status === 'ready' && names.coverage && (
            <p>
              Names ({selected?.label ?? ready.language}): fish {names.coverage.fish.named}/
              {names.coverage.fish.total} · maps {names.coverage.maps.named}/{names.coverage.maps.total}
              {names.coverage.fish.named < names.coverage.fish.total &&
                ` — ${names.coverage.fish.total - names.coverage.fish.named} fish show their Latin name instead`}
            </p>
          )}
        </div>
      )}
    </section>
  );
}
