import { useCallback, useEffect, useRef, useState } from 'react';
import type { Catalog } from '../domain/types.ts';
import {
  FALLBACK_MOUNTS,
  LocalFsError,
  type LocalFs,
  type MountedFileList,
} from '../local/localFs.ts';
import { inspectGameFolder, loadNamesFor, type GameFolder, type NamesState } from '../local/inspect.ts';
import { mountFromInput, mountsToLocalFs, pickGameFolder, pickerSupport, type PickerSupport } from '../local/picker.ts';
import { SETTINGS_KEYS, browserStorage, parsePickerMode, readSetting, writeSetting } from './settings.ts';

/**
 * idle     – nothing picked
 * picker   – native dialog (and the browser's permission bubble) is open, waiting for the user
 * picking  – a folder was chosen; verifying / reading it
 * ready    – verified; `folder` and `names` are set
 * error    – something failed; `error` says what
 */
export type GameFolderStatus = 'idle' | 'picker' | 'picking' | 'ready' | 'error';

export interface GameFolderController {
  status: GameFolderStatus;
  error: string | null;
  /** Non-error feedback (e.g. "selection was cancelled"). */
  notice: string | null;
  picker: PickerSupport;
  /** True when the three folder inputs are shown (always in Firefox; optional in Chrome/Edge). */
  manualPicks: boolean;
  /** Present once a folder passed verification. */
  folder: GameFolder | null;
  /** Names for `folder.language` (meaningful once `folder` is set). */
  names: NamesState;
  fallbackCount: number;
  /** Files found in each fallback pick (0 = not picked yet). */
  fallbackFiles: number[];
  pickFolder: () => void;
  mountFallback: (index: number, subpath: string, files: FileList | null) => void;
  useManualPicks: () => void;
  useNativePicker: () => void;
  setLanguage: (language: string) => void;
}

/**
 * Owns the picked game folder for the whole app: picking, verification,
 * language choice (persisted) and the parsed names of the chosen language.
 */
export function useGameFolder(catalog: Catalog | null): GameFolderController {
  const [status, setStatus] = useState<GameFolderStatus>('idle');
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [folder, setFolder] = useState<GameFolder | null>(null);
  const [names, setNames] = useState<NamesState>({ status: 'loading' });
  const [fallbackFiles, setFallbackFiles] = useState<number[]>(() => FALLBACK_MOUNTS.map(() => 0));
  const [picker] = useState<PickerSupport>(() => pickerSupport());
  const [manualPicks, setManualPicks] = useState<boolean>(
    () => parsePickerMode(readSetting(browserStorage(), SETTINGS_KEYS.pickerMode)) === 'manual',
  );
  const fallbackMounts = useRef<(MountedFileList | null)[]>(FALLBACK_MOUNTS.map(() => null));
  const loadCounter = useRef(0);
  const catalogRef = useRef<Catalog | null>(catalog);
  catalogRef.current = catalog;

  const fail = useCallback((reason: unknown): void => {
    setError(reason instanceof Error ? reason.message : String(reason));
    setStatus('error');
  }, []);

  const switchMode = useCallback((manual: boolean): void => {
    setManualPicks(manual);
    writeSetting(browserStorage(), SETTINGS_KEYS.pickerMode, manual ? 'manual' : 'native');
    setError(null);
    setNotice(null);
    setStatus((current) => (current === 'picker' || current === 'error' ? 'idle' : current));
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
      setNotice(null);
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
    setError(null);
    setNotice(null);
    setStatus('picker'); // feedback while the native dialog / permission bubble is open
    pickGameFolder()
      .then((fs) => inspectAndSet(fs))
      .catch((reason: unknown) => {
        if (reason instanceof LocalFsError && reason.code === 'PICK_CANCELLED') {
          setStatus((current) => (current === 'picker' ? 'idle' : current));
          setNotice(
            `${reason.message} Two steps are needed: in the folder dialog select the game folder and click ` +
              '“Select Folder”; then click “Allow” in the small browser popup under the address bar. ' +
              'If no popup appears or it keeps cancelling, use “Pick folders manually” instead.',
          );
          return;
        }
        fail(reason);
      });
  }, [fail, inspectAndSet]);

  const mountFallback = useCallback(
    (index: number, subpath: string, files: FileList | null): void => {
      fallbackMounts.current[index] = files && files.length > 0 ? mountFromInput(subpath, files) : null;
      const counts = fallbackMounts.current.map((mount) => mount?.files.length ?? 0);
      setFallbackFiles(counts);
      if (counts.every((count) => count > 0)) {
        void inspectAndSet(mountsToLocalFs(fallbackMounts.current));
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

  const fallbackCount = fallbackFiles.filter((count) => count > 0).length;

  return {
    status,
    error,
    notice,
    picker,
    manualPicks: manualPicks || !picker.supported,
    folder,
    names,
    fallbackCount,
    fallbackFiles,
    pickFolder,
    mountFallback,
    useManualPicks: () => switchMode(true),
    useNativePicker: () => switchMode(false),
    setLanguage,
  };
}
