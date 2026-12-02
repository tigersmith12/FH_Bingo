import { useEffect, useState } from 'react';
import { parseCatalog } from './domain/catalog.ts';
import type { Catalog } from './domain/types.ts';
import { GameFolderPanel } from './ui/GameFolderPanel.tsx';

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

export default function App() {
  const [catalogStatus, setCatalogStatus] = useState<CatalogStatus>({ state: 'loading' });

  useEffect(() => {
    const controller = new AbortController();
    loadCatalog(controller.signal)
      .then((catalog) => setCatalogStatus({ state: 'ready', catalog }))
      .catch((error: unknown) => {
        if (controller.signal.aborted) return;
        setCatalogStatus({
          state: 'error',
          message: error instanceof Error ? error.message : String(error),
        });
      });
    return () => controller.abort();
  }, []);

  const catalog = catalogStatus.state === 'ready' ? catalogStatus.catalog : null;

  return (
    <>
      <header className="app-header">
        <h1>FH_Bingo</h1>
        <p>Bingo cards for Fisher Online — foundation scaffold, card UI not built yet.</p>
      </header>

      <main>
        <section className="card" aria-labelledby="status-heading">
          <h2 id="status-heading">Species catalog</h2>
          {catalogStatus.state === 'loading' && <p>Loading the catalog…</p>}
          {catalogStatus.state === 'ready' && (
            <ul className="status-line">
              <li>
                <span className="label">catalog version</span>
                <span className="ok">{catalogStatus.catalog.catalogVersion}</span>
              </li>
              <li>
                <span className="label">fish</span>
                <span className="ok">{catalogStatus.catalog.fish.length}</span>
              </li>
              <li>
                <span className="label">maps</span>
                <span className="ok">{catalogStatus.catalog.maps.length}</span>
              </li>
            </ul>
          )}
          {catalogStatus.state === 'error' && (
            <p className="error" role="alert">
              Could not load the catalog: {catalogStatus.message}
            </p>
          )}
        </section>

        <GameFolderPanel catalog={catalog} />

        <section className="card" aria-labelledby="next-heading">
          <h2 id="next-heading">Next up (M1 → M2)</h2>
          <ul>
            <li>Localization parsers: fishLang.txt / maps.txt / _LANGINFO.xml (waiting for file samples)</li>
            <li>Bingo grid UI with manual marking (3×3 / 5×5 / 7×7, FREE centre)</li>
            <li>Settings, win detection (lines + blackout) and localStorage persistence</li>
          </ul>
        </section>
      </main>

      <footer className="app-footer">
        Unofficial fan project — not affiliated with Fisher Online, R-Age LLC, or FisherHUB.
      </footer>
    </>
  );
}
