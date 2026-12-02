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
    if (error instanceof DOMException && error.name === 'AbortError') {
      throw new LocalFsError('PICK_CANCELLED', 'Folder selection was cancelled.');
    }
    throw new LocalFsError('PICK_FAILED', `Could not open the folder picker: ${String(error)}`);
  }
  return handleToLocalFs(handle);
}

/**
 * Converts one folder <input>'s selection into a mount. `webkitRelativePath` is
 * `"<picked folder name>/<rest of path>"`; the folder name is stripped so the
 * remaining path is relative to the mount point.
 */
export function mountFromInput(subpath: string, files: Iterable<File> | ArrayLike<File> | null): MountedFileList {
  const picked = Array.from(files ?? []).map((file) => {
    const relative = file.webkitRelativePath;
    const slash = relative.indexOf('/');
    return { relativePath: slash === -1 ? '' : relative.slice(slash + 1), file };
  });
  return { subpath, files: picked };
}

export function mountsToLocalFs(mounts: readonly (MountedFileList | null)[]): LocalFs {
  const present = mounts.filter((mount): mount is MountedFileList => mount !== null);
  return fileListsToLocalFs(present);
}
