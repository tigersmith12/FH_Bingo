import { useEffect, useState } from 'react';
import { parseCatalog } from './domain/catalog.ts';
import type { Catalog } from './domain/types.ts';
import { useGameFolder } from './state/useGameFolder.ts';
import { AssetGalleryPage } from './ui/AssetGalleryPage.tsx';
import { BingoCardPage } from './ui/BingoCardPage.tsx';
import { GameFolderPanel } from './ui/GameFolderPanel.tsx';
import { routeHref, type Route } from './ui/hashRoute.ts';
import { useHashRoute } from './ui/useHashRoute.ts';

type CatalogStatus =
  | { state: 'loading' }
  | { state: 'ready'; catalog: Catalog }
  | { state: 'error'; message: string };

/**
 * Loads the committed factual catalog through the same boundary validator the
 * card generator uses. The path is relative so it resolves under the GitHub
 * Pages subpath as well as locally.
 */
async function loadCatalog(signal: AbortSignal): Promise<Catalog> {
  const response = await fetch('./data/catalog.json', { signal });
  if (!response.ok) {
    throw new Error(`catalog.json responded ${response.status}`);
  }
  return parseCatalog(await response.json());
}

const NAV: readonly { route: Route; label: string }[] = [
  { route: 'home', label: 'Home' },
  { route: 'card', label: 'Bingo Card' },
  { route: 'gallery', label: 'Assets & names' },
];

function CatalogCard({ status }: { status: CatalogStatus }) {
  return (
    <section className="card" aria-labelledby="status-heading">
      <h2 id="status-heading">Species catalog</h2>
      {status.state === 'loading' && <p>Loading the catalog…</p>}
      {status.state === 'ready' && (
        <ul className="status-line">
          <li>
            <span className="label">catalog version</span>
            <span className="ok">{status.catalog.catalogVersion}</span>
          </li>
          <li>
            <span className="label">fish</span>
            <span className="ok">{status.catalog.fish.length}</span>
          </li>
          <li>
            <span className="label">maps</span>
            <span className="ok">{status.catalog.maps.length}</span>
          </li>
        </ul>
      )}
      {status.state === 'error' && (
        <p className="error" role="alert">
          Could not load the catalog: {status.message}
        </p>
      )}
    </section>
  );
}

export default function App() {
  const [catalogStatus, setCatalogStatus] = useState<CatalogStatus>({ state: 'loading' });
  const [folderOpen, setFolderOpen] = useState<boolean>(false);
  const route = useHashRoute();
  const catalog = catalogStatus.state === 'ready' ? catalogStatus.catalog : null;
  const game = useGameFolder(catalog);

  useEffect(() => {
    const controller = new AbortController();
    loadCatalog(controller.signal)
      .then((loaded) => setCatalogStatus({ state: 'ready', catalog: loaded }))
      .catch((error: unknown) => {
        if (controller.signal.aborted) return;
        setCatalogStatus({ state: 'error', message: error instanceof Error ? error.message : String(error) });
      });
    return () => controller.abort();
  }, []);

  return (
    <>
      <header className="app-header">
        <h1>FH_Bingo</h1>
        <p>Bingo cards for Fisher Online — foundation scaffold, card UI not built yet.</p>
        <nav className="app-nav" aria-label="Pages">
          {NAV.map((entry) => (
            <a key={entry.route} href={routeHref(entry.route)} aria-current={route === entry.route ? 'page' : undefined}>
              {entry.label}
            </a>
          ))}
        </nav>
      </header>

      <div className="corner-settings">
        <a
          href={routeHref('gallery')}
          className="corner-cog-btn"
          title="Assets & names gallery"
          aria-label="Assets & names gallery"
        >
          🖼️
        </a>
        <button
          type="button"
          className="corner-cog-btn"
          onClick={() => setFolderOpen((v) => !v)}
          aria-expanded={folderOpen}
          title="Game folder settings"
        >
          ⚙️
        </button>
        {folderOpen && (
          <div className="corner-popover" role="dialog" aria-label="Game folder settings">
            <GameFolderPanel game={game} />
          </div>
        )}
      </div>

      <main>
        {route === 'home' && (
          <>
            <CatalogCard status={catalogStatus} />
            <section className="card" aria-labelledby="next-heading">
              <h2 id="next-heading">Next up (M2)</h2>
              <ul>
                <li>Bingo grid UI with manual marking (3×3 / 5×5 / 7×7, FREE centre)</li>
                <li>Settings, win detection (lines + blackout) and localStorage persistence</li>
                <li>Map-scope card sizes: owner decision pending (5×5 fits 17 of 32 maps)</li>
              </ul>
            </section>
          </>
        )}

        {route === 'card' && catalog && (
          <BingoCardPage catalog={catalog} game={game} />
        )}
        {route === 'card' && !catalog && (
          <CatalogCard status={catalogStatus} />
        )}

        {route === 'gallery' && catalog && (
          <AssetGalleryPage catalog={catalog} game={game} />
        )}
        {route === 'gallery' && !catalog && (
          <CatalogCard status={catalogStatus} />
        )}
      </main>

      <footer className="app-footer">
        Unofficial fan project — not affiliated with Fisher Online, R-Age LLC, or FisherHUB.
      </footer>
    </>
  );
}
