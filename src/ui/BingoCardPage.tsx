import { useEffect, useMemo, useState } from 'react';
import { generateCard, requiredSpeciesCount } from '../domain/card.ts';
import { buildPool } from '../domain/catalog.ts';
import { normalizeSeed } from '../domain/rng.ts';
import type { Card, CardScope, Catalog } from '../domain/types.ts';
import { clearCardMarks, daubedCount, isBlackout, isDaubed, toggleCellMark, winningLines } from '../domain/win.ts';
import { FISH_TEXTURES_SUBPATH } from '../local/gamePaths.ts';
import type { LocalFs } from '../local/localFs.ts';
import { resolveFishName, resolveMapName } from '../local/localization.ts';
import { loadCard, loadCardSettings, saveCard, saveCardSettings, type CardSize } from '../state/cardStorage.ts';
import type { useGameFolder } from '../state/useGameFolder.ts';

const CARD_SIZES: readonly CardSize[] = [3, 4, 5, 6, 7];

function hashSeedString(input: string): number {
  const trimmed = input.trim();
  if (/^-?\d+$/.test(trimmed)) {
    return normalizeSeed(Number(trimmed));
  }
  let h = 2166136261;
  for (let i = 0; i < trimmed.length; i++) {
    h ^= trimmed.charCodeAt(i);
    h = Math.imul(h, 16777619);
  }
  return normalizeSeed(h);
}

function randomSeed(): number {
  if (typeof crypto !== 'undefined' && crypto.getRandomValues) {
    const buf = new Uint32Array(1);
    crypto.getRandomValues(buf);
    return buf[0] ?? 1;
  }
  return normalizeSeed(Math.floor(Math.random() * 0xffffffff));
}

function useTextureUrl(fs: LocalFs | null, path: string | null): string | null {
  const [url, setUrl] = useState<string | null>(null);
  useEffect(() => {
    if (!fs || !path) {
      setUrl(null);
      return;
    }
    let cancelled = false;
    let objectUrl: string | null = null;
    fs.readFileUrl(path)
      .then((nextUrl) => {
        if (cancelled) {
          URL.revokeObjectURL(nextUrl);
          return;
        }
        objectUrl = nextUrl;
        setUrl(nextUrl);
      })
      .catch(() => {
        if (!cancelled) setUrl(null);
      });
    return () => {
      cancelled = true;
      if (objectUrl) URL.revokeObjectURL(objectUrl);
    };
  }, [fs, path]);
  return url;
}

function BingoSquare({
  marked,
  isFree,
  isWinning,
  fs,
  texPath,
  label,
  onToggle,
}: {
  marked: boolean;
  isFree: boolean;
  isWinning: boolean;
  fs: LocalFs | null;
  texPath: string | null;
  label: string;
  onToggle: () => void;
}) {
  const texUrl = useTextureUrl(fs, texPath);

  return (
    <button
      type="button"
      className={[
        'bingo-cell',
        marked ? 'is-marked' : '',
        isFree ? 'is-free' : '',
        isWinning ? 'is-winning' : '',
      ]
        .filter(Boolean)
        .join(' ')}
      onClick={onToggle}
      disabled={isFree}
      aria-pressed={marked}
      title={label}
    >
      {isFree ? (
        <span className="bingo-free-badge">FREE</span>
      ) : (
        <>
          {texUrl ? (
            <img className="bingo-thumb" src={texUrl} alt="" loading="lazy" />
          ) : (
            <span className="bingo-thumb-placeholder" aria-hidden="true">
              🐟
            </span>
          )}
          <span className="bingo-label">{label}</span>
        </>
      )}
    </button>
  );
}

export function BingoCardPage({ catalog, game }: { catalog: Catalog; game: ReturnType<typeof useGameFolder> }) {
  const savedSettings = useMemo(() => loadCardSettings(), []);
  const [scopeKind, setScopeKind] = useState<'global' | 'map'>(savedSettings?.scopeKind ?? 'global');
  const [mapId, setMapId] = useState<number>(savedSettings?.mapId ?? catalog.maps[0]?.id ?? 1);
  const [size, setSize] = useState<CardSize>(savedSettings?.size ?? 5);
  const [seedInput, setSeedInput] = useState<string>('');
  const [card, setCard] = useState<Card>(() => {
    const existing = loadCard();
    if (existing) return existing;
    const initialPool = buildPool(catalog, 'global');
    const initialCard = generateCard({ size: 5, pool: initialPool, seed: randomSeed(), scope: 'global' });
    saveCard(initialCard);
    return initialCard;
  });

  const fs = game.status === 'ready' ? (game.folder?.fs ?? null) : null;
  const names = game.names.status === 'ready' ? game.names.tables : null;

  const fishById = useMemo(() => new Map(catalog.fish.map((f) => [f.id, f])), [catalog]);
  const selectedMap = useMemo(() => catalog.maps.find((m) => m.id === mapId) ?? catalog.maps[0], [catalog, mapId]);

  const activeScope: CardScope = scopeKind === 'map' ? 'map' : 'global';

  const activePool = useMemo(
    () => buildPool(catalog, activeScope, selectedMap ? { mapId: selectedMap.id } : undefined),
    [catalog, activeScope, selectedMap],
  );

  // If the selected map has fewer fish than the current size needs, step down to the largest fitting size.
  useEffect(() => {
    if (requiredSpeciesCount(size) > activePool.length) {
      const fitting = [...CARD_SIZES].reverse().find((s) => requiredSpeciesCount(s) <= activePool.length) ?? 3;
      setSize(fitting);
    }
  }, [activePool.length, size]);

  useEffect(() => {
    saveCardSettings({ size, scopeKind, mapId: selectedMap?.id ?? null });
  }, [size, scopeKind, selectedMap]);

  function handleNewCard() {
    const seed = seedInput.trim() ? hashSeedString(seedInput) : randomSeed();
    const next = generateCard({ size, pool: activePool, seed, scope: activeScope });
    setCard(next);
    saveCard(next);
  }

  function handleToggleCell(index: number) {
    const next = toggleCellMark(card, index);
    setCard(next);
    saveCard(next);
  }

  function handleResetMarks() {
    const next = clearCardMarks(card);
    setCard(next);
    saveCard(next);
  }

  const lines = useMemo(() => winningLines(card), [card]);
  const blackout = useMemo(() => isBlackout(card), [card]);
  const progress = useMemo(() => daubedCount(card), [card]);
  const winningIndices = useMemo(() => {
    const set = new Set<number>();
    for (const line of lines) {
      for (const idx of line.cells) set.add(idx);
    }
    return set;
  }, [lines]);

  const cardScopeLabel = useMemo(() => {
    const scope = card.settings.scope;
    if (scope === 'global') return 'All maps (Global)';
    if (scope === 'map') return 'Single map';
    return 'Custom pool';
  }, [card.settings.scope]);

  return (
    <section className="card" aria-labelledby="bingo-heading">
      <div className="bingo-header">
        <div>
          <h2 id="bingo-heading">Bingo Card</h2>
          <p className="bingo-meta">
            {card.settings.size}×{card.settings.size} · {cardScopeLabel} · Seed <code>{card.seed}</code> · {progress.daubed}/{progress.total} marked
          </p>
        </div>
        <div className="bingo-actions">
          <button type="button" className="btn-secondary" onClick={handleResetMarks}>
            Reset marks
          </button>
        </div>
      </div>

      <div className="bingo-controls">
        <label className="control-field">
          <span>Scope</span>
          <select value={scopeKind} onChange={(e) => setScopeKind(e.target.value === 'map' ? 'map' : 'global')}>
            <option value="global">All maps ({catalog.fish.length} fish)</option>
            <option value="map">Single map</option>
          </select>
        </label>

        {scopeKind === 'map' && selectedMap && (
          <label className="control-field">
            <span>Map</span>
            <select value={selectedMap.id} onChange={(e) => setMapId(Number(e.target.value))}>
              {catalog.maps.map((m) => (
                <option key={m.id} value={m.id}>
                  {names ? resolveMapName(names, m) : `Map #${m.id}`} ({m.fishIds.length})
                </option>
              ))}
            </select>
          </label>
        )}

        <label className="control-field">
          <span>Size</span>
          <select value={size} onChange={(e) => setSize(Number(e.target.value) as CardSize)}>
            {CARD_SIZES.map((s) => {
              const needed = requiredSpeciesCount(s);
              const fits = needed <= activePool.length;
              return (
                <option key={s} value={s} disabled={!fits}>
                  {s}×{s} ({needed} fish){!fits ? ' — too few' : ''}
                </option>
              );
            })}
          </select>
        </label>

        <label className="control-field">
          <span>Seed (optional)</span>
          <input
            type="text"
            value={seedInput}
            onChange={(e) => setSeedInput(e.target.value)}
            placeholder="Random"
          />
        </label>

        <button type="button" className="btn-primary" onClick={handleNewCard}>
          New Card
        </button>
      </div>

      {scopeKind === 'map' && selectedMap && activePool.length < requiredSpeciesCount(7) && (
        <p className="bingo-note">
          {names ? resolveMapName(names, selectedMap) : `Map #${selectedMap.id}`} has {activePool.length} species — sizes needing more than{' '}
          {activePool.length} are disabled.
        </p>
      )}

      {(blackout || lines.length > 0) && (
        <div className="bingo-banner" role="status">
          {blackout ? 'BLACKOUT! Every square marked.' : `BINGO! ${lines.length} ${lines.length === 1 ? 'line' : 'lines'} completed.`}
        </div>
      )}

      <div
        className="bingo-grid"
        style={{ gridTemplateColumns: `repeat(${card.settings.size}, minmax(0, 1fr))` }}
        role="grid"
        aria-label="Bingo card"
      >
        {card.cells.map((cell, index) => {
          const isFree = cell.speciesId === null;
          const species = cell.speciesId !== null ? (fishById.get(cell.speciesId) ?? null) : null;
          const label = species
            ? (names ? resolveFishName(names, species) : (species.latinName ?? `#${species.id}`))
            : isFree
              ? 'FREE'
              : `#${cell.speciesId}`;
          const texPath = species && fs && species.gameId !== null ? `${FISH_TEXTURES_SUBPATH}/${species.gameId}.png` : null;
          return (
            <BingoSquare
              key={`${card.seed}-${index}`}
              marked={isDaubed(cell)}
              isFree={isFree}
              isWinning={winningIndices.has(index)}
              fs={fs}
              texPath={texPath}
              label={label}
              onToggle={() => handleToggleCell(index)}
            />
          );
        })}
      </div>
    </section>
  );
}
