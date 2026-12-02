import { useEffect, useState } from 'react';
import { parseCatalog } from './domain/catalog.ts';

interface CatalogSummary {
  catalogVersion: number;
  fishCount: number;
  mapCount: number;
}

type CatalogStatus =
  | { state: 'loading' }
  | { state: 'ready'; summary: CatalogSummary }
  | { state: 'error'; message: string };

/**
 * Loads the committed factual catalog through the same boundary validator the
 * card generator uses. The path is relative so it resolves under the GitHub
 * Pages subpath as well as locally.
 */
async function loadCatalogSummary(signal: AbortSignal): Promise<CatalogSummary> {
  const response = await fetch('./data/catalog.json', { signal });
  if (!response.ok) {
    throw new Error(`catalog.json responded ${response.status}`);
  }
  const catalog = parseCatalog(await response.json());
  return {
    catalogVersion: catalog.catalogVersion,
    fishCount: catalog.fish.length,
    mapCount: catalog.maps.length,
  };
}

export default function App() {
  const [status, setStatus] = useState<CatalogStatus>({ state: 'loading' });

  useEffect(() => {
    const controller = new AbortController();
    loadCatalogSummary(controller.signal)
      .then((summary) => setStatus({ state: 'ready', summary }))
      .catch((error: unknown) => {
        if (controller.signal.aborted) return;
        const message = error instanceof Error ? error.message : String(error);
        setStatus({ state: 'error', message });
      });
    return () => controller.abort();
  }, []);

  return (
    <>
      <header className="app-header">
        <h1>FH_Bingo</h1>
        <p>Bingo cards for Fisher Online — foundation scaffold, card UI not built yet.</p>
      </header>

      <main>
        <section className="card" aria-labelledby="status-heading">
          <h2 id="status-heading">Foundation check</h2>
          {status.state === 'loading' && <p>Loading the species catalog…</p>}
          {status.state === 'ready' && (
            <ul className="status-line">
              <li>
                <span className="label">catalog version</span>
                <span className="ok">{status.summary.catalogVersion}</span>
              </li>
              <li>
                <span className="label">fish</span>
                <span className="ok">{status.summary.fishCount}</span>
              </li>
              <li>
                <span className="label">maps</span>
                <span className="ok">{status.summary.mapCount}</span>
              </li>
            </ul>
          )}
          {status.state === 'error' && (
            <p className="error" role="alert">
              Could not load the catalog: {status.message}
            </p>
          )}
        </section>

        <section className="card" aria-labelledby="next-heading">
          <h2 id="next-heading">Next up (M1 → M2)</h2>
          <ul>
            <li>Bingo grid UI with manual marking (3×3 / 5×5 / 7×7, FREE centre)</li>
            <li>Settings, win detection (lines + blackout) and localStorage persistence</li>
            <li>Bring-your-own art: load the game's fish textures from a local folder</li>
          </ul>
        </section>
      </main>

      <footer className="app-footer">
        Unofficial fan project — not affiliated with Fisher Online, R-Age LLC, or FisherHUB.
      </footer>
    </>
  );
}
