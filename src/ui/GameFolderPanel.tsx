import { useRef, useState } from 'react';
import type { Catalog } from '../domain/types.ts';
import { gamePaths } from '../local/gamePaths.ts';
import {
  FALLBACK_MOUNTS,
  LocalFsError,
  discoverLanguages,
  textureCoverage,
  verifyGameLayout,
  type LocalFs,
  type MountedFileList,
  type TextureCoverage,
} from '../local/localFs.ts';
import { mountFromInput, mountsToLocalFs, pickGameFolder, supportsDirectoryPicker } from '../local/picker.ts';
import { SETTINGS_KEYS, browserStorage, readSetting, writeSetting } from '../state/settings.ts';

const PATHS = gamePaths();

type Status =
  | { state: 'idle' }
  | { state: 'picking' }
  | { state: 'error'; message: string }
  | {
      state: 'ready';
      fs: LocalFs;
      languages: string[];
      language: string;
      coverage: TextureCoverage | null;
    };

interface Props {
  catalog: Catalog | null;
}

function describeError(error: unknown): string {
  if (error instanceof LocalFsError) return error.message;
  return error instanceof Error ? error.message : String(error);
}

/** Verify → discover languages → count textures. Throws (LocalFsError) on any problem. */
async function inspect(fs: LocalFs, catalog: Catalog | null, preferredLanguage: string | null): Promise<Status> {
  await verifyGameLayout(fs, PATHS);
  const languages = await discoverLanguages(fs, PATHS);
  if (languages.length === 0) {
    throw new LocalFsError(
      'NOT_A_GAME_INSTALL',
      'No language folders with fishLang.txt and maps.txt were found under theFisher_Data/StreamingAssets/Localization.',
    );
  }
  const language = preferredLanguage && languages.includes(preferredLanguage) ? preferredLanguage : languages[0];
  if (language === undefined) throw new LocalFsError('NOT_A_GAME_INSTALL', 'No languages found.');
  const coverage = catalog ? await textureCoverage(fs, PATHS, catalog) : null;
  return { state: 'ready', fs, languages, language, coverage };
}

export function GameFolderPanel({ catalog }: Props) {
  const [status, setStatus] = useState<Status>({ state: 'idle' });
  const [canPick] = useState(() => supportsDirectoryPicker());
  const fallbackMounts = useRef<(MountedFileList | null)[]>(FALLBACK_MOUNTS.map(() => null));
  const [fallbackCount, setFallbackCount] = useState(0);

  async function inspectAndSet(fs: LocalFs): Promise<void> {
    setStatus({ state: 'picking' });
    try {
      setStatus(await inspect(fs, catalog, readSetting(browserStorage(), SETTINGS_KEYS.gameLanguage)));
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
    fallbackMounts.current[index] =
      files && files.length > 0 ? mountFromInput(subpath, files) : null;
    const count = fallbackMounts.current.filter((mount) => mount !== null).length;
    setFallbackCount(count);
    if (count === FALLBACK_MOUNTS.length) void inspectAndSet(mountsToLocalFs(fallbackMounts.current));
  }

  function onLanguageChange(language: string): void {
    writeSetting(browserStorage(), SETTINGS_KEYS.gameLanguage, language);
    setStatus((current) => (current.state === 'ready' ? { ...current, language } : current));
  }

  const ready = status.state === 'ready' ? status : null;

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
          <p className="ok">✓ Fisher Online install found</p>
          <label className="field">
            <span>Language</span>
            <select value={ready.language} onChange={(event) => onLanguageChange(event.target.value)}>
              {ready.languages.map((language) => (
                <option key={language} value={language}>
                  {language}
                </option>
              ))}
            </select>
          </label>
          {ready.coverage && (
            <p>
              Textures found: fish {ready.coverage.fish.found}/{ready.coverage.fish.total} · maps{' '}
              {ready.coverage.maps.found}/{ready.coverage.maps.total}
              {(ready.coverage.fish.found < ready.coverage.fish.total ||
                ready.coverage.maps.found < ready.coverage.maps.total) &&
                ' — some textures are missing from this install'}
            </p>
          )}
        </div>
      )}
    </section>
  );
}
