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
  const { status, error, folder, names, canPick, fallbackCount } = game;
  const selected = folder?.languages.find((option) => option.folder === folder.language);
  const label = selected?.label ?? folder?.language ?? '';

  return (
    <section className="card" aria-labelledby="game-folder-heading">
      <h2 id="game-folder-heading">Game folder</h2>
      <p className="hint">
        Fish and map names and pictures are read from your own Fisher Online install, right here in
        your browser. Nothing is uploaded or stored.
      </p>

      {canPick ? (
        <button type="button" className="btn" onClick={game.pickFolder} disabled={status === 'picking'}>
          {folder ? 'Change game folder…' : 'Pick game folder…'}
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
                onChange={(event) => game.mountFallback(index, mount.subpath, event.target.files)}
              />
            </label>
          ))}
        </div>
      )}

      {status === 'picking' && <p role="status">Reading your game folder…</p>}
      {status === 'error' && error && (
        <p className="error" role="alert">
          {error}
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
