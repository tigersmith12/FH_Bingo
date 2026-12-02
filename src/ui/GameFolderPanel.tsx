import { FALLBACK_MOUNTS, type TextureCoverage } from '../local/localFs.ts';
import type { NameCoverage } from '../local/localization.ts';
import type { GameFolderController } from '../state/useGameFolder.ts';

interface Props {
  game: GameFolderController;
}

function Coverage({ textures, names }: { textures: TextureCoverage | null; names: NameCoverage | null }) {
  return (
    <>
      {textures && (
        <p>
          Textures: fish {textures.fish.found}/{textures.fish.total} · maps {textures.maps.found}/
          {textures.maps.total}
          {(textures.fish.found < textures.fish.total || textures.maps.found < textures.maps.total) &&
            ' — some textures are missing from this install'}
        </p>
      )}
      {names && (
        <p>
          Names: fish {names.fish.named}/{names.fish.total} · maps {names.maps.named}/{names.maps.total}
          {names.fish.named < names.fish.total &&
            ` — ${names.fish.total - names.fish.named} fish show their Latin name instead`}
        </p>
      )}
    </>
  );
}

/** Settings card for the picked game folder; state lives in `useGameFolder`. */
export function GameFolderPanel({ game }: Props) {
  const { status, error, notice, picker, manualPicks, folder, names, fallbackCount, fallbackFiles } = game;
  const selected = folder?.languages.find((option) => option.folder === folder.language);
  const label = selected?.label ?? folder?.language ?? '';

  return (
    <section className="card" aria-labelledby="game-folder-heading">
      <h2 id="game-folder-heading">Game folder</h2>
      <p className="hint">
        Fish and map names and pictures are read from your own Fisher Online install, right here in
        your browser. Nothing is uploaded or stored.
      </p>
      <p className="hint diagnostic">{picker.detail}</p>

      {!manualPicks && (
        <div className="field">
          <button type="button" className="btn" onClick={game.pickFolder} disabled={status === 'picker' || status === 'picking'}>
            {folder ? 'Change game folder…' : 'Pick game folder…'}
          </button>
          {picker.supported && (
            <button type="button" className="link" onClick={game.useManualPicks}>
              Pick folders manually instead (no permission popup)
            </button>
          )}
        </div>
      )}

      {manualPicks && (
        <div className="field">
          <p className="hint">
            Pick these three folders from your install, one per row ({fallbackCount}/
            {FALLBACK_MOUNTS.length} picked). Picking a parent folder (e.g. the whole game folder)
            also works — the right sub-folder is detected.
          </p>
          {FALLBACK_MOUNTS.map((mount, index) => {
            const count = fallbackFiles[index] ?? 0;
            return (
              <label key={mount.subpath} className="field">
                <span>
                  {mount.label}
                  {count > 0 && <span className="ok"> ✓ {count} files</span>}
                </span>
                <input
                  type="file"
                  {...{ webkitdirectory: '', multiple: true }}
                  onChange={(event) => game.mountFallback(index, mount.subpath, event.target.files)}
                />
              </label>
            );
          })}
          {picker.supported && (
            <button type="button" className="link" onClick={game.useNativePicker}>
              Use the one-click folder picker instead
            </button>
          )}
        </div>
      )}

      {status === 'picker' && (
        <p role="status">
          Waiting for you: choose the game folder (the one containing <code>theFisher_Data</code>),
          click “Select Folder”, then “Allow” in the browser popup under the address bar…
        </p>
      )}
      {status === 'picking' && <p role="status">Reading your game folder…</p>}
      {status === 'error' && error && (
        <p className="error" role="alert">
          {error}
        </p>
      )}
      {status === 'idle' && notice && (
        <p className="notice" role="status">
          {notice}
        </p>
      )}

      {folder && (
        <div className="status-block" role="status">
          <p className="ok">
            ✓ Fisher Online install found — {folder.languages.length} language
            {folder.languages.length === 1 ? '' : 's'}
          </p>
          <label className="field">
            <span>Language</span>
            <select value={folder.language} onChange={(event) => game.setLanguage(event.target.value)}>
              {folder.languages.map((option) => (
                <option key={option.folder} value={option.folder}>
                  {option.label}
                </option>
              ))}
            </select>
          </label>

          {names.status === 'loading' && <p>Loading names ({label})…</p>}
          {names.status === 'error' && (
            <p className="error" role="alert">
              Could not read the {label} files: {names.message}
            </p>
          )}
          {names.status === 'ready' && (
            <>
              <p>
                Names loaded for <strong>{label}</strong>
              </p>
              <Coverage textures={folder.textures} names={names.coverage} />
            </>
          )}
        </div>
      )}
    </section>
  );
}
