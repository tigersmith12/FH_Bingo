import { useEffect, useState } from 'react';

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
 * Loads the committed factual catalog. The path is relative so it resolves
 * under the GitHub Pages subpath as well as locally. Shape is checked at the
 * boundary; the full validator lands with the domain types in the next step.
 */
async function loadCatalogSummary(signal: AbortSignal): Promise<CatalogSummary> {
  const response = await fetch('./data/catalog.json', { signal });
  if (!response.ok) {
    throw new Error(`catalog.json responded ${response.status}`);
  }
  const data: unknown = await response.json();
  if (
    typeof data !== 'object' ||
    data === null ||
    !Array.isArray((data as { fish?: unknown }).fish) ||
    !Array.isArray((data as { maps?: unknown }).maps)
  ) {
    throw new Error('catalog.json does not look like a catalog (fish/maps arrays missing)');
  }
  const catalog = data as { catalogVersion?: unknown; fish: unknown[]; maps: unknown[] };
  return {
    catalogVersion: typeof catalog.catalogVersion === 'number' ? catalog.catalogVersion : 0,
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
        <p>Bingo cards for Fisher Online — scaffold placeholder, no cards yet.</p>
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
          <h2 id="next-heading">Next up (M1)</h2>
          <ul>
            <li>Domain types + seeded card generation (mulberry32)</li>
            <li>Bingo grid UI with manual marking</li>
            <li>Settings, win detection and localStorage persistence</li>
          </ul>
        </section>
      </main>

      <footer className="app-footer">
        Unofficial fan project — not affiliated with Fisher Online, R-Age LLC, or FisherHUB.
      </footer>
    </>
  );
}
