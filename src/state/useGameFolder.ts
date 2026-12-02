import { useCallback, useEffect, useRef, useState } from 'react';
import type { Catalog } from '../domain/types.ts';
import {
  FALLBACK_MOUNTS,
  LocalFsError,
  fileListsToLocalFs,
  type LocalFs,
  type MountedFileList,
} from '../local/localFs.ts';
import { inspectGameFolder, loadNamesFor, type GameFolder, type NamesState } from '../local/inspect.ts';
import { mountFromInput, pickGameFolder, supportsDirectoryPicker } from '../local/picker.ts';
import { SETTINGS_KEYS, browserStorage, readSetting, writeSetting } from './settings.ts';

export type GameFolderStatus = 'idle' | 'picking' | 'ready' | 'error';

export interface GameFolderController {
  status: GameFolderStatus;
  error: string | null;
  /** Present once a folder passed verification. */
  folder: GameFolder | null;
  /** Names for `folder.language` (meaningful once `folder` is set). */
  names: NamesState;
  canPick: boolean;
  fallbackCount: number;
  pickFolder: () => void;
  mountFallback: (index: number, subpath: string, files: FileList | null) => void;
  setLanguage: (language: string) => void;
}

/**
 * Owns the picked game folder for the whole app: picking, verification,
 * language choice (persisted) and the parsed names of the chosen language.
 */
export function useGameFolder(catalog: Catalog | null): GameFolderController {
  const [status, setStatus] = useState<GameFolderStatus>('idle');
  const [error, setError] = useState<string | null>(null);
  const [folder, setFolder] = useState<GameFolder | null>(null);
  const [names, setNames] = useState<NamesState>({ status: 'loading' });
  const [fallbackCount, setFallbackCount] = useState(0);
  const fallbackMounts = useRef<(MountedFileList | null)[]>(FALLBACK_MOUNTS.map(() => null));
  const loadCounter = useRef(0);
  const catalogRef = useRef<Catalog | null>(catalog);
  catalogRef.current = catalog;

  const fail = useCallback((reason: unknown): void => {
    if (reason instanceof LocalFsError && reason.code === 'PICK_CANCELLED') {
      setStatus((current) => (current === 'picking' ? 'idle' : current));
      return;
    }
    setError(reason instanceof Error ? reason.message : String(reason));
    setStatus('error');
  }, []);

  const loadNames = useCallback(async (target: GameFolder): Promise<void> => {
    loadCounter.current += 1;
    const loadId = loadCounter.current;
    setNames({ status: 'loading' });
    const result = await loadNamesFor(target.fs, target.language, catalogRef.current);
    if (loadCounter.current === loadId) setNames(result); // ignore results superseded by a newer pick/change
  }, []);

  const inspectAndSet = useCallback(
    async (fs: LocalFs): Promise<void> => {
      setStatus('picking');
      setError(null);
      try {
        const inspected = await inspectGameFolder(fs, catalogRef.current, readSetting(browserStorage(), SETTINGS_KEYS.gameLanguage));
        setFolder(inspected);
        setStatus('ready');
        await loadNames(inspected);
      } catch (reason) {
        fail(reason);
      }
    },
    [fail, loadNames],
  );

  const pickFolder = useCallback((): void => {
    pickGameFolder()
      .then((fs) => inspectAndSet(fs))
      .catch(fail);
  }, [fail, inspectAndSet]);

  const mountFallback = useCallback(
    (index: number, subpath: string, files: FileList | null): void => {
      fallbackMounts.current[index] = files && files.length > 0 ? mountFromInput(subpath, files) : null;
      const count = fallbackMounts.current.filter((mount) => mount !== null).length;
      setFallbackCount(count);
      if (count === FALLBACK_MOUNTS.length) {
        void inspectAndSet(fileListsToLocalFs(fallbackMounts.current.filter((m): m is MountedFileList => m !== null)));
      }
    },
    [inspectAndSet],
  );

  const setLanguage = useCallback(
    (language: string): void => {
      writeSetting(browserStorage(), SETTINGS_KEYS.gameLanguage, language);
      setFolder((current) => {
        if (!current || current.language === language) return current;
        const next: GameFolder = { ...current, language };
        void loadNames(next);
        return next;
      });
    },
    [loadNames],
  );

  // If the catalog finished loading only after the folder was picked, re-run the
  // names once so the coverage numbers are computed against it.
  const hadCatalog = useRef(catalog !== null);
  const folderRef = useRef<GameFolder | null>(null);
  folderRef.current = folder;
  useEffect(() => {
    if (catalog && !hadCatalog.current && folderRef.current) void loadNames(folderRef.current);
    hadCatalog.current = catalog !== null;
  }, [catalog, loadNames]);

  return {
    status,
    error,
    folder,
    names,
    canPick: supportsDirectoryPicker(),
    fallbackCount,
    pickFolder,
    mountFallback,
    setLanguage,
  };
}
