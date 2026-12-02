import { useEffect, useMemo, useState } from 'react';
import type { Catalog } from '../domain/types.ts';
import { gamePaths } from '../local/gamePaths.ts';
import { buildGalleryItems, type GalleryItem } from '../local/gallery.ts';
import type { GameFolderController } from '../state/useGameFolder.ts';

const PATHS = gamePaths();
/** Files per batch when creating object URLs — keeps the picker handle queue short. */
const BATCH_SIZE = 24;

interface Props {
  catalog: Catalog;
  game: GameFolderController;
}

interface ItemTileProps {
  item: GalleryItem;
  url: string | null;
  loading: boolean;
}

function Tile({ item, url, loading }: ItemTileProps) {
  return (
    <figure className="tile">
      {url ? (
        <img src={url} alt="" loading="lazy" />
      ) : (
        <div className="tile-placeholder" aria-hidden="true">
          {item.texturePath === null ? 'no game mapping' : loading ? '…' : 'no texture'}
        </div>
      )}
      <figcaption>
        <div className="tile-name" title={item.name}>
          {item.name}
        </div>
        {item.latin && (
          <div className="tile-latin" title={item.latin}>
            {item.latin}
          </div>
        )}
        <div className="tile-ids">
          {item.kind} {item.id}
          {item.gameId !== null ? ` · game ${item.gameId}` : ''}
        </div>
      </figcaption>
    </figure>
  );
}

function Section({ title, items, urls, loading }: { title: string; items: GalleryItem[]; urls: ReadonlyMap<string, string>; loading: boolean }) {
  if (items.length === 0) return null;
  return (
    <section className="card" aria-labelledby={`gallery-${title.toLowerCase()}`}>
      <h2 id={`gallery-${title.toLowerCase()}`}>
        {title} <span className="muted">({items.length})</span>
      </h2>
      <div className="gallery-grid">
        {items.map((item) => (
          <Tile key={`${item.kind}-${item.id}`} item={item} url={item.texturePath ? (urls.get(item.texturePath) ?? null) : null} loading={loading} />
        ))}
      </div>
    </section>
  );
}

/** Test page: every catalog fish/map with its texture from the install and its name in the chosen language. */
export function AssetGalleryPage({ catalog, game }: Props) {
  const folder = game.folder;
  const tables = game.names.status === 'ready' ? game.names.tables : null;
  const items = useMemo(() => buildGalleryItems(catalog, tables, PATHS), [catalog, tables]);

  const [filter, setFilter] = useState('');
  const [urls, setUrls] = useState<Map<string, string>>(new Map());
  const [loading, setLoading] = useState(false);

  // Create object URLs for every texture in batches; revoke them all on cleanup.
  useEffect(() => {
    if (!folder) return;
    let cancelled = false;
    const created: string[] = [];
    const paths = [...items.fish, ...items.maps].map((item) => item.texturePath).filter((p): p is string => p !== null);
    setLoading(true);
    (async () => {
      for (let start = 0; start < paths.length; start += BATCH_SIZE) {
        const batch = paths.slice(start, start + BATCH_SIZE);
        const settled = await Promise.all(
          batch.map(async (path) => {
            try {
              return { path, url: await folder.fs.readFileUrl(path) };
            } catch {
              return null; // missing texture — shown as a placeholder
            }
          }),
        );
        const found = settled.filter((entry): entry is { path: string; url: string } => entry !== null);
        for (const entry of found) created.push(entry.url);
        if (cancelled) return;
        setUrls((previous) => {
          const next = new Map(previous);
          for (const entry of found) next.set(entry.path, entry.url);
          return next;
        });
      }
    })().finally(() => {
      if (!cancelled) setLoading(false);
    });
    return () => {
      cancelled = true;
      for (const url of created) URL.revokeObjectURL(url);
      setUrls(new Map());
    };
  }, [folder, items]);

  const needle = filter.trim().toLowerCase();
  const matches = (item: GalleryItem): boolean =>
    needle.length === 0 ||
    item.name.toLowerCase().includes(needle) ||
    (item.latin ?? '').toLowerCase().includes(needle) ||
    String(item.id) === needle ||
    (item.gameId !== null && String(item.gameId) === needle);

  if (!folder) {
    return (
      <section className="card">
        <h2>Assets &amp; names</h2>
        <p className="hint">Pick your game folder above first — this page then shows every fish and map with its picture and name.</p>
      </section>
    );
  }

  const shown = { fish: items.fish.filter(matches), maps: items.maps.filter(matches) };
  const total = items.fish.length + items.maps.length;
  const found = [...items.fish, ...items.maps].filter((item) => item.texturePath !== null && urls.has(item.texturePath)).length;

  return (
    <>
      <section className="card">
        <h2>Assets &amp; names</h2>
        <p className="hint">
          {loading
            ? `Loading textures… ${found}/${total}`
            : `Textures loaded: ${found}/${total} (missing ones show a placeholder)`}
          {game.names.status === 'ready' && <> · names in {folder.languages.find((o) => o.folder === folder.language)?.label ?? folder.language}</>}
        </p>
        <label className="field">
          <span>Filter</span>
          <input
            type="search"
            value={filter}
            onChange={(event) => setFilter(event.target.value)}
            placeholder="name, Latin name or id…"
            aria-label="Filter by name, Latin name or id"
          />
        </label>
      </section>
      <Section title="Fish" items={shown.fish} urls={urls} loading={loading} />
      <Section title="Maps" items={shown.maps} urls={urls} loading={loading} />
    </>
  );
}
