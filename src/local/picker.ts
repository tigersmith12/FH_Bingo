/**
 * Browser-side picking of the game folder. Everything here touches DOM APIs
 * only inside functions, so the module can be imported by Node tests.
 *
 *   Chrome / Edge  → `pickGameFolder()` uses the File System Access API: one
 *                    pick of the game root, then `handleToLocalFs`.
 *   Firefox/other  → three folder <input type="file" webkitdirectory> picks,
 *                    converted with `mountFromInput` and `fileListsToLocalFs`.
 */
import {
  LocalFsError,
  fileListsToLocalFs,
  handleToLocalFs,
  type LocalFs,
  type MountedFileList,
} from './localFs.ts';

interface DirectoryPickerOptions {
  id?: string;
  mode?: 'read' | 'readwrite';
  startIn?: string;
}

type DirectoryPicker = (options?: DirectoryPickerOptions) => Promise<FileSystemDirectoryHandle>;

function directoryPicker(): DirectoryPicker | undefined {
  if (typeof window === 'undefined') return undefined;
  return (window as { showDirectoryPicker?: DirectoryPicker }).showDirectoryPicker;
}

export function supportsDirectoryPicker(): boolean {
  return typeof directoryPicker() === 'function';
}

/** Human-readable browser name for diagnostics. */
export function browserLabel(): string {
  if (typeof navigator === 'undefined') return 'unknown browser';
  const ua = navigator.userAgent;
  if (/Edg\//.test(ua)) return 'Edge';
  if (/OPR\//.test(ua)) return 'Opera';
  if (/Chrome\//.test(ua)) return 'Chrome';
  if (/Firefox\//.test(ua)) return 'Firefox';
  if (/Safari\//.test(ua)) return 'Safari';
  return 'unknown browser';
}

export interface PickerSupport {
  supported: boolean;
  browser: string;
  /** One line for the settings card. */
  detail: string;
}

export function pickerSupport(): PickerSupport {
  const browser = browserLabel();
  return supportsDirectoryPicker()
    ? { supported: true, browser, detail: `Native folder picker available (${browser}).` }
    : {
        supported: false,
        browser,
        detail: `This browser (${browser}) has no native folder picker — use the three folder picks below.`,
      };
}

/** Lets the user pick the game root; rejects with PICK_CANCELLED when they back out. */
export async function pickGameFolder(): Promise<LocalFs> {
  const picker = directoryPicker();
  if (!picker) {
    throw new LocalFsError('UNSUPPORTED', 'This browser cannot pick folders — use the three folder inputs instead.');
  }
  let handle: FileSystemDirectoryHandle;
  try {
    handle = await picker({ id: 'fh-bingo-game-folder', mode: 'read' });
  } catch (error) {
    // Chrome/Edge: AbortError both when the dialog is cancelled and when the
    // permission bubble ("Allow reading files?") is dismissed — keep the detail.
    const detail = error instanceof DOMException ? `${error.name}: ${error.message}` : String(error);
    if (error instanceof DOMException && error.name === 'AbortError') {
      throw new LocalFsError('PICK_CANCELLED', `The browser cancelled the folder pick (${detail}).`);
    }
    throw new LocalFsError('PICK_FAILED', `Could not open the folder picker: ${detail}`);
  }
  return handleToLocalFs(handle);
}

/**
 * Converts one folder <input>'s selection into a mount for `subpath`.
 * `webkitRelativePath` is `"<picked folder name>/<rest>"`; the folder name is
 * stripped so the result is relative to the mount point. If the user picked a
 * parent of the expected folder (e.g. the whole game root), the leading
 * `<subpath>/` is stripped too, so a sloppy pick still lands correctly.
 */
export function mountFromInput(subpath: string, files: Iterable<File> | ArrayLike<File> | null): MountedFileList {
  const list = Array.from(files ?? []);
  const relatives = list.map((file) => {
    const relative = file.webkitRelativePath;
    const slash = relative.indexOf('/');
    return slash === -1 ? '' : relative.slice(slash + 1);
  });
  const wanted = subpath.toLowerCase();
  const allUnderSubpath =
    relatives.length > 0 && relatives.every((relative) => relative.toLowerCase().startsWith(`${wanted}/`));
  const picked = list.map((file, index) => {
    const relative = relatives[index] ?? '';
    return { relativePath: allUnderSubpath ? relative.slice(subpath.length + 1) : relative, file };
  });
  return { subpath, files: picked };
}

export function mountsToLocalFs(mounts: readonly (MountedFileList | null)[]): LocalFs {
  const present = mounts.filter((mount): mount is MountedFileList => mount !== null);
  return fileListsToLocalFs(present);
}
