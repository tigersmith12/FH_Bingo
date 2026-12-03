import { useEffect, useMemo, useRef, useState } from 'react';
import { FISH_SIZE_LABELS, generateCard, generateVariantCard, requiredSpeciesCount } from '../domain/card.ts';
import { buildPool } from '../domain/catalog.ts';
import { parseDraftText, resolveCatches, type DraftCatch } from '../domain/draft.ts';
import { normalizeSeed } from '../domain/rng.ts';
import { fallbackLocalizationTables } from '../local/fallback-fish-names.ts';
import type { Card, CardScope, Catalog } from '../domain/types.ts';
import { clearCardMarks, daubedCount, isBlackout, isDaubed, toggleCellMark, winningLines } from '../domain/win.ts';
import { FISH_TEXTURES_SUBPATH } from '../local/gamePaths.ts';
import type { LocalFs } from '../local/localFs.ts';
import { resolveFallbackMapName } from '../local/fallback-map-names.ts';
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

function loadImage(src: string): Promise<HTMLImageElement | null> {
  return new Promise((resolve) => {
    const img = new Image();
    img.crossOrigin = 'anonymous';
    img.onload = () => resolve(img);
    img.onerror = () => resolve(null);
    img.src = src;
  });
}

function randomSeed(): number {
  if (typeof crypto !== 'undefined' && crypto.getRandomValues) {
    const buf = new Uint32Array(1);
    crypto.getRandomValues(buf);
    return buf[0] ?? 1;
  }
  return normalizeSeed(Math.floor(Math.random() * 0xffffffff));
}

function useTextureUrl(
  fs: LocalFs | null,
  path: string | null,
  fallbackPath: string | null = null,
  publicUrl: string | null = null,
  publicFallbackUrl: string | null = null,
): string | null {
  const [url, setUrl] = useState<string | null>(null);
  useEffect(() => {
    if (!fs) {
      setUrl(publicUrl ?? publicFallbackUrl);
      return;
    }
    if (!path) {
      setUrl(null);
      return;
    }
    let cancelled = false;
    let objectUrl: string | null = null;
    fs.readFileUrl(path)
      .catch(() => (fallbackPath ? fs.readFileUrl(fallbackPath) : Promise.reject(new Error('missing'))))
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
  }, [fs, path, fallbackPath, publicUrl, publicFallbackUrl]);
  return url;
}

function BingoSquare({
  marked,
  isFree,
  isWinning,
  fs,
  texPath,
  fallbackTexPath,
  publicTexUrl,
  publicFallbackTexUrl,
  publicUnknownTexUrl,
  preferLatin,
  label,
  onToggle,
}: {
  marked: boolean;
  isFree: boolean;
  isWinning: boolean;
  fs: LocalFs | null;
  texPath: string | null;
  fallbackTexPath: string | null;
  publicTexUrl: string | null;
  publicFallbackTexUrl: string | null;
  publicUnknownTexUrl: string | null;
  preferLatin: boolean;
  label: string;
  onToggle: () => void;
}) {
  // When Latin names are on we never load real textures — show the ? fish instead.
  const texUrlFromFs = useTextureUrl(fs, texPath, fallbackTexPath, publicTexUrl, publicFallbackTexUrl);
  const texUrl = preferLatin ? null : texUrlFromFs;
  const [imgFailed, setImgFailed] = useState(false);
  const [triedFallback, setTriedFallback] = useState(false);

  useEffect(() => {
    setImgFailed(false);
    setTriedFallback(false);
  }, [texUrl]);

  const activeSrc = triedFallback ? publicFallbackTexUrl : texUrl;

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
          {activeSrc && !imgFailed ? (
            <img
              className="bingo-thumb"
              src={activeSrc}
              alt=""
              loading="lazy"
              onError={() => {
                if (!triedFallback && publicFallbackTexUrl && activeSrc !== publicFallbackTexUrl) {
                  setTriedFallback(true);
                } else {
                  setImgFailed(true);
                }
              }}
            />
          ) : (
            <img
              className="bingo-thumb"
              src={publicUnknownTexUrl ?? `./assets/unknown-fish/unknown-0.png`}
              alt=""
              loading="lazy"
            />
          )}
          <span className="bingo-label">{label}</span>
        </>
      )}
    </button>
  );
}

export function BingoCardPage({ catalog, game }: { catalog: Catalog; game: ReturnType<typeof useGameFolder> }) {
  const savedSettings = useMemo(() => loadCardSettings(), []);
  const [scopeKind, setScopeKind] = useState<'global' | 'map' | 'multi-map'>(savedSettings?.scopeKind ?? 'global');
  const [mapId, setMapId] = useState<number>(savedSettings?.mapId ?? catalog.maps[0]?.id ?? 1);
  const [selectedMapIds, setSelectedMapIds] = useState<number[]>(() =>
    savedSettings?.selectedMapIds?.length ? [...savedSettings.selectedMapIds] : catalog.maps.slice(0, 2).map((m) => m.id),
  );
  const [includeSizes, setIncludeSizes] = useState<boolean>(savedSettings?.includeSizes ?? false);
  const [preferLatin, setPreferLatin] = useState<boolean>(savedSettings?.preferLatin ?? false);
  const [size, setSize] = useState<CardSize>(savedSettings?.size ?? 5);
  const [seedInput, setSeedInput] = useState<string>('');
  const [copiedLink, setCopiedLink] = useState<boolean>(false);
  const fileInputRef = useRef<HTMLInputElement>(null);
  const folderInputRef = useRef<HTMLInputElement>(null);
  const [folderImportInProgress, setFolderImportInProgress] = useState(false);
  const [importResult, setImportResult] = useState<{
    marked: number;
    total: number;
    unresolved: number[];
  } | null>(null);
  const [card, setCard] = useState<Card>(() => {
    const existing = loadCard();
    if (existing) return existing;
    const initialPool = buildPool(catalog, 'global');
    const initialCard = generateCard({ size: 5, pool: initialPool, seed: randomSeed(), scope: 'global' });
    saveCard(initialCard);
    return initialCard;
  });

  const fs = game.status === 'ready' ? (game.folder?.fs ?? null) : null;

  const names = game.names.status === 'ready' ? game.names.tables : fallbackLocalizationTables;

  const fishById = useMemo(() => new Map(catalog.fish.map((f) => [f.id, f])), [catalog]);
  const selectedMap = useMemo(() => catalog.maps.find((m) => m.id === mapId) ?? catalog.maps[0], [catalog, mapId]);

  const activeScope: CardScope = scopeKind === 'global' ? 'global' : scopeKind === 'map' ? 'map' : 'custom';

  const activePool = useMemo(() => {
    if (scopeKind === 'global') return buildPool(catalog, 'global');
    if (scopeKind === 'map') return buildPool(catalog, 'map', selectedMap ? { mapId: selectedMap.id } : undefined);
    const idSet = new Set<number>();
    for (const id of selectedMapIds) {
      const m = catalog.maps.find((entry) => entry.id === id);
      if (m) {
        for (const fid of m.fishIds) idSet.add(fid);
      }
    }
    return [...idSet];
  }, [catalog, scopeKind, selectedMap, selectedMapIds]);

  const effectivePoolCount = includeSizes ? activePool.length * FISH_SIZE_LABELS.length : activePool.length;

  // If the selected pool has fewer entries than the current size needs, step down to the largest fitting size.
  useEffect(() => {
    if (effectivePoolCount > 0 && requiredSpeciesCount(size) > effectivePoolCount) {
      const fitting = [...CARD_SIZES].reverse().find((s) => requiredSpeciesCount(s) <= effectivePoolCount) ?? 3;
      setSize(fitting);
    }
  }, [effectivePoolCount, size]);

  useEffect(() => {
    saveCardSettings({ size, scopeKind, mapId: selectedMap?.id ?? null, selectedMapIds, includeSizes, preferLatin });
  }, [size, scopeKind, selectedMap, selectedMapIds, includeSizes, preferLatin]);

  function handleNewCard() {
    if (effectivePoolCount < requiredSpeciesCount(size)) return;
    const seed = seedInput.trim() ? hashSeedString(seedInput) : randomSeed();
    const next = includeSizes
      ? generateVariantCard({ size, pool: activePool, seed, scope: activeScope })
      : generateCard({ size, pool: activePool, seed, scope: activeScope });
    setCard(next);
    saveCard(next);
    setImportResult(null);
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

  function handleCopyShareLink() {
    const params = new URLSearchParams();
    params.set('s', String(card.settings.size));
    params.set('seed', String(card.seed));
    params.set('scope', scopeKind);
    if (scopeKind === 'map' && selectedMap) {
      params.set('maps', String(selectedMap.id));
    } else if (scopeKind === 'multi-map' && selectedMapIds.length > 0) {
      params.set('maps', selectedMapIds.join(','));
    }
    if (includeSizes) params.set('sizes', '1');
    const url = `${window.location.origin}${window.location.pathname}#/card?${params.toString()}`;
    navigator.clipboard?.writeText(url).then(() => {
      setCopiedLink(true);
      setTimeout(() => setCopiedLink(false), 2000);
    }).catch(() => {});
  }

  function handleImportCatchData() {
    fileInputRef.current?.click();
  }

  function handleImportDraftsFolder() {
    folderInputRef.current?.click();
  }

  async function processRawCatches(rawCatches: DraftCatch[]) {
    const { resolved, unresolved } = resolveCatches(rawCatches, catalog);
    const caughtIds = new Set(resolved.map((c) => c.catalogId));

    let marked = 0;
    const next = {
      ...card,
      cells: card.cells.map((cell) => {
        if (cell.speciesId !== null && !cell.marked && caughtIds.has(cell.speciesId)) {
          marked++;
          return { ...cell, marked: true };
        }
        return cell;
      }),
    };

    setCard(next);
    saveCard(next);
    setImportResult({ marked, total: resolved.length, unresolved });
  }

  async function handleFilesSelected(files: FileList | null) {
    if (!files || files.length === 0) return;

    const rawCatches: DraftCatch[] = [];
    for (const file of files) {
      const text = await file.text();
      const c = parseDraftText(text);
      if (c) rawCatches.push(c);
    }

    await processRawCatches(rawCatches);
  }

  async function handleFolderSelected(files: FileList | null) {
    if (!files || files.length === 0) return;

    setFolderImportInProgress(true);

    const rawCatches: DraftCatch[] = [];
    // Only process .json files from the selected folder
    for (const file of files) {
      if (!file.name.endsWith('.json')) continue;
      try {
        const text = await file.text();
        const c = parseDraftText(text);
        if (c) rawCatches.push(c);
      } catch {
        // skip unreadable files
      }
    }

    setFolderImportInProgress(false);
    await processRawCatches(rawCatches);
  }

  async function handleShareImage() {
    const size = card.settings.size;
    const cellSize = 140;
    const pad = 24;
    const headerH = 110;
    const canvas = document.createElement('canvas');
    canvas.width = pad * 2 + size * cellSize;
    canvas.height = headerH + pad * 2 + size * cellSize;
    const ctx = canvas.getContext('2d');
    if (!ctx) return;

    // Background
    ctx.fillStyle = '#0d1117';
    ctx.fillRect(0, 0, canvas.width, canvas.height);

    // Preload unknown-fish placeholders (used as fallback when textures are missing)
    const unknownImgs: HTMLImageElement[] = [];
    for (let i = 0; i < 2; i++) {
      const img = await loadImage(`./assets/unknown-fish/unknown-${i}.png`);
      if (img) unknownImgs.push(img);
    }

    // Border
    ctx.strokeStyle = '#444';
    ctx.lineWidth = 3;
    ctx.strokeRect(pad / 2, pad / 2, canvas.width - pad, canvas.height - pad);

    // Header: title + map/scope name
    ctx.fillStyle = '#f0f6fc';
    ctx.font = 'bold 28px system-ui, sans-serif';
    ctx.textAlign = 'left';
    ctx.fillText('FH_Bingo', pad, pad + 34);
    ctx.font = '18px system-ui, sans-serif';
    ctx.fillStyle = '#8b949e';
    const mapName = scopeKind === 'map' && selectedMap
      ? names
        ? resolveMapName(names, selectedMap)
        : resolveFallbackMapName(selectedMap.gameId ?? selectedMap.id) ?? `Map #${selectedMap.id}`
      : scopeKind === 'multi-map' && selectedMapIds.length > 0
        ? `${selectedMapIds.length} maps`
        : 'All maps (Global)';
    ctx.fillText(`${size}×${size} · ${mapName} · Seed ${card.seed}`, pad, pad + 66);

    // Grid
    const gridX = pad;
    const gridY = headerH + pad;
    const lineWidth = 3;
    const freeLabel = 'FREE';

    for (let r = 0; r < size; r++) {
      for (let c = 0; c < size; c++) {
        const index = r * size + c;
        const cell = card.cells[index];
        if (!cell) continue;
        const isFree = cell.speciesId === null;
        const marked = isDaubed(cell);
        const isWinning = winningIndices.has(index);

        const x = gridX + c * cellSize;
        const y = gridY + r * cellSize;
        const inner = cellSize - lineWidth * 2;

        // Cell bg
        ctx.fillStyle = marked ? '#238636' : isFree ? '#1f6feb' : '#161b22';
        ctx.fillRect(x + lineWidth, y + lineWidth, inner, inner);

        // Winning outline
        if (isWinning) {
          ctx.strokeStyle = '#ffd700';
          ctx.lineWidth = 4;
          ctx.strokeRect(x + lineWidth / 2, y + lineWidth / 2, inner + lineWidth, inner + lineWidth);
        }

        if (isFree) {
          ctx.fillStyle = '#ffffff';
          ctx.font = 'bold 16px system-ui, sans-serif';
          ctx.textAlign = 'center';
          ctx.textBaseline = 'middle';
          ctx.fillText(freeLabel, x + cellSize / 2, y + cellSize / 2);
        } else {
          const species = cell.speciesId !== null ? (fishById.get(cell.speciesId) ?? null) : null;
          const baseLabel = species
            ? (preferLatin
                ? (species.latinName ?? (names ? resolveFishName(names, species) : `#${species.id}`))
                : (names ? resolveFishName(names, species) : (species.latinName ?? `#${species.id}`)))
            : `#${cell.speciesId}`;
          const sizeLabel = cell.sizeVariant !== undefined ? FISH_SIZE_LABELS[cell.sizeVariant] : null;
          const label = sizeLabel ? `${baseLabel} (${sizeLabel})` : baseLabel;

          // Texture
          let texUrl: string | null = null;
          if (species && species.gameId !== null) {
            if (cell.sizeVariant !== undefined) {
              texUrl = `./local-assets/Textures/Fish/${species.gameId}_${cell.sizeVariant}.png`;
            } else {
              texUrl = `./local-assets/Textures/Fish/${species.gameId}.png`;
            }
          }

            if (texUrl) {
              const img = await loadImage(texUrl);
              if (img) {
                ctx.drawImage(img, x + lineWidth + 4, y + lineWidth + 4, inner - 8, inner - 8);
              } else if (unknownImgs.length > 0) {
                const unknownImg = unknownImgs[(cell.sizeVariant ?? 0) % unknownImgs.length];
                if (unknownImg) {
                  ctx.drawImage(unknownImg, x + lineWidth + 4, y + lineWidth + 4, inner - 8, inner - 8);
                } else {
                  ctx.fillStyle = '#ffffff';
                  ctx.font = '32px system-ui, sans-serif';
                  ctx.textAlign = 'center';
                  ctx.textBaseline = 'middle';
                  ctx.fillText('🐟', x + cellSize / 2, y + cellSize / 2 + 4);
                }
              } else {
                ctx.fillStyle = '#ffffff';
                ctx.font = '32px system-ui, sans-serif';
                ctx.textAlign = 'center';
                ctx.textBaseline = 'middle';
                ctx.fillText('🐟', x + cellSize / 2, y + cellSize / 2 + 4);
              }
            } else if (unknownImgs.length > 0) {
              const unknownImg = unknownImgs[(cell.sizeVariant ?? 0) % unknownImgs.length];
              if (unknownImg) {
                ctx.drawImage(unknownImg, x + lineWidth + 4, y + lineWidth + 4, inner - 8, inner - 8);
              } else {
                ctx.fillStyle = '#ffffff';
                ctx.font = '32px system-ui, sans-serif';
                ctx.textAlign = 'center';
                ctx.textBaseline = 'middle';
                ctx.fillText('🐟', x + cellSize / 2, y + cellSize / 2 + 4);
              }
            } else {
              ctx.fillStyle = '#ffffff';
              ctx.font = '32px system-ui, sans-serif';
              ctx.textAlign = 'center';
              ctx.textBaseline = 'middle';
              ctx.fillText('🐟', x + cellSize / 2, y + cellSize / 2 + 4);
            }

          // Label below texture
          ctx.fillStyle = '#f0f6fc';
          ctx.font = '12px system-ui, sans-serif';
          ctx.textAlign = 'center';
          ctx.textBaseline = 'top';
          const maxWidth = inner - 8;
          ctx.fillText(label, x + cellSize / 2, y + cellSize - lineWidth - 2, maxWidth);

          // Mark indicator
          if (marked) {
            ctx.fillStyle = '#ffffff';
            ctx.font = 'bold 20px system-ui, sans-serif';
            ctx.textAlign = 'right';
            ctx.textBaseline = 'top';
            ctx.fillText('✓', x + cellSize - lineWidth - 8, y + lineWidth + 4);
          }
        }
      }
    }

    // Download
    const link = document.createElement('a');
    link.download = `fh-bingo-${mapName.replace(/[^a-z0-9]+/gi, '-').toLowerCase()}-${card.seed}.png`;
    link.href = canvas.toDataURL('image/png');
    document.body.appendChild(link);
    link.click();
    document.body.removeChild(link);
  }

  // Load card from share link query params if present (e.g. #/card?s=5&seed=123&scope=global)
  useEffect(() => {
    const hash = window.location.hash;
    const qIdx = hash.indexOf('?');
    if (qIdx === -1) return;
    const params = new URLSearchParams(hash.slice(qIdx + 1));
    const sParam = Number(params.get('s'));
    const seedParam = Number(params.get('seed'));
    if (!Number.isInteger(sParam) || sParam < 3 || sParam > 7 || !Number.isFinite(seedParam)) return;
    const targetSize = sParam as CardSize;
    const scopeParam = params.get('scope');
    const targetScopeKind: 'global' | 'map' | 'multi-map' =
      scopeParam === 'map' ? 'map' : scopeParam === 'multi-map' ? 'multi-map' : 'global';
    const mapsParam = (params.get('maps') ?? '')
      .split(',')
      .map((n) => Number(n.trim()))
      .filter((n) => Number.isInteger(n) && n > 0);
    const targetIncludeSizes = params.get('sizes') === '1';

    let pool: number[];
    let cardScope: CardScope = 'global';
    if (targetScopeKind === 'map' && mapsParam[0]) {
      pool = buildPool(catalog, 'map', { mapId: mapsParam[0] });
      cardScope = 'map';
      setMapId(mapsParam[0]);
    } else if (targetScopeKind === 'multi-map' && mapsParam.length > 0) {
      const idSet = new Set<number>();
      for (const id of mapsParam) {
        const m = catalog.maps.find((entry) => entry.id === id);
        if (m) for (const fid of m.fishIds) idSet.add(fid);
      }
      pool = [...idSet];
      cardScope = 'custom';
      setSelectedMapIds(mapsParam);
    } else {
      pool = buildPool(catalog, 'global');
    }

    const effectiveCount = targetIncludeSizes ? pool.length * FISH_SIZE_LABELS.length : pool.length;
    if (effectiveCount < requiredSpeciesCount(targetSize)) return;

    setScopeKind(targetScopeKind);
    setIncludeSizes(targetIncludeSizes);
    setSize(targetSize);
    const next = targetIncludeSizes
      ? generateVariantCard({ size: targetSize, pool, seed: seedParam, scope: cardScope })
      : generateCard({ size: targetSize, pool, seed: seedParam, scope: cardScope });
    setCard(next);
    saveCard(next);
  }, [catalog]);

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
          <button type="button" className="btn-secondary" onClick={handleCopyShareLink}>
            {copiedLink ? 'Copied!' : 'Copy share link'}
          </button>
          <button type="button" className="btn-secondary" onClick={handleShareImage}>
            Share as image
          </button>
          <button type="button" className="btn-secondary" onClick={handleImportCatchData}>
            Import catch data
          </button>
          <button type="button" className="btn-secondary" onClick={handleImportDraftsFolder} disabled={folderImportInProgress}>
            {folderImportInProgress ? 'Importing…' : 'Import drafts folder'}
          </button>
          <span className="import-hint">drafts: C:\\Users\\&lt;user&gt;\\AppData\\Local\\FisherHUB\\Mod\\drafts</span>
          <button type="button" className="btn-secondary" onClick={handleResetMarks}>
            Reset marks
          </button>
        </div>
        <input
          ref={fileInputRef}
          type="file"
          accept=".json"
          multiple
          hidden
          onChange={(e) => handleFilesSelected(e.target.files)}
        />
        <input
          ref={folderInputRef}
          type="file"
          webkitdirectory
          multiple
          hidden
          onChange={(e) => handleFolderSelected(e.target.files)}
        />
      </div>

      <div className="bingo-controls">
        <label className="control-field">
          <span>Scope</span>
          <select
            value={scopeKind}
            onChange={(e) => {
              const v = e.target.value;
              setScopeKind(v === 'map' ? 'map' : v === 'multi-map' ? 'multi-map' : 'global');
            }}
          >
            <option value="global">All maps ({catalog.fish.length} fish)</option>
            <option value="map">Single map</option>
            <option value="multi-map">Multiple maps</option>
          </select>
        </label>

        <label className="control-field control-checkbox">
          <input
            type="checkbox"
            checked={includeSizes}
            onChange={(e) => setIncludeSizes(e.target.checked)}
          />
          <span>Include fish sizes (Tiny – Trophy)</span>
        </label>

        <label className="control-field control-checkbox">
          <input
            type="checkbox"
            checked={preferLatin}
            onChange={(e) => setPreferLatin(e.target.checked)}
          />
          <span>Show Latin names</span>
        </label>

        {scopeKind === 'map' && selectedMap && (
          <label className="control-field">
            <span>Map</span>
            <select value={selectedMap.id} onChange={(e) => setMapId(Number(e.target.value))}>
              {catalog.maps.map((m) => (
                <option key={m.id} value={m.id}>
                  {names
                    ? resolveMapName(names, m)
                    : resolveFallbackMapName(m.gameId ?? m.id) ?? `Map #${m.id}`} ({m.fishIds.length})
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
              const fits = needed <= effectivePoolCount;
              return (
                <option key={s} value={s} disabled={!fits}>
                  {s}×{s} ({needed} {includeSizes ? 'entries' : 'fish'}){!fits ? ' — too few' : ''}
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

        <button type="button" className="btn-primary" onClick={handleNewCard} disabled={effectivePoolCount < requiredSpeciesCount(size)}>
          New Card
        </button>
      </div>

      {scopeKind === 'multi-map' && (
        <div className="multi-map-picker">
          <div className="multi-map-actions">
            <span>Selected maps ({selectedMapIds.length} · {activePool.length} fish):</span>
            <button type="button" className="btn-secondary" onClick={() => setSelectedMapIds(catalog.maps.map((m) => m.id))}>
              Select all
            </button>
            <button type="button" className="btn-secondary" onClick={() => setSelectedMapIds([])}>
              Clear
            </button>
          </div>
          <div className="multi-map-list">
            {catalog.maps.map((m) => {
              const checked = selectedMapIds.includes(m.id);
              return (
                <label key={m.id} className="multi-map-item">
                  <input
                    type="checkbox"
                    checked={checked}
                    onChange={(e) => {
                      if (e.target.checked) {
                        setSelectedMapIds((prev) => [...prev, m.id]);
                      } else {
                        setSelectedMapIds((prev) => prev.filter((id) => id !== m.id));
                      }
                    }}
                  />
                  <span>{names
                    ? resolveMapName(names, m)
                    : resolveFallbackMapName(m.gameId ?? m.id) ?? `Map #${m.id}`} ({m.fishIds.length})</span>
                </label>
              );
            })}
          </div>
        </div>
      )}

      {scopeKind !== 'global' && effectivePoolCount < requiredSpeciesCount(7) && (
        <p className="bingo-note">
          Current pool has {effectivePoolCount} {includeSizes ? 'entries' : 'species'} — sizes needing more than{' '}
          {effectivePoolCount} are disabled.
        </p>
      )}

      {(blackout || lines.length > 0) && (
        <div className="bingo-banner" role="status">
          {blackout ? 'BLACKOUT! Every square marked.' : `BINGO! ${lines.length} ${lines.length === 1 ? 'line' : 'lines'} completed.`}
        </div>
      )}
      {importResult && (
        <p className="bingo-note" role="status">
          Imported {importResult.marked} of {importResult.total} caught fish marked on this card.{importResult.unresolved.length > 0 ? ` ${importResult.unresolved.length} fish not in catalog.` : ''}
        </p>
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
          const baseLabel = species
            ? (preferLatin
                ? (species.latinName ?? (names ? resolveFishName(names, species) : `#${species.id}`))
                : (names ? resolveFishName(names, species) : (species.latinName ?? `#${species.id}`)))
            : isFree
              ? 'FREE'
              : `#${cell.speciesId}`;
          const sizeLabel = cell.sizeVariant !== undefined ? FISH_SIZE_LABELS[cell.sizeVariant] : null;
          const label = sizeLabel ? `${baseLabel} (${sizeLabel})` : baseLabel;
          const fallbackTexPath = species && fs && species.gameId !== null ? `${FISH_TEXTURES_SUBPATH}/${species.gameId}.png` : null;
          const texPath =
            species && fs && species.gameId !== null && cell.sizeVariant !== undefined
              ? `${FISH_TEXTURES_SUBPATH}/${species.gameId}_${cell.sizeVariant}.png`
              : fallbackTexPath;
          const publicFallbackTexUrl =
            species && species.gameId !== null ? `./local-assets/Textures/Fish/${species.gameId}.png` : null;
          const publicTexUrl =
            species && species.gameId !== null && cell.sizeVariant !== undefined
              ? `./local-assets/Textures/Fish/${species.gameId}_${cell.sizeVariant}.png`
              : publicFallbackTexUrl;
          const publicUnknownTexUrl =
            species ? `./assets/unknown-fish/unknown-${cell.sizeVariant ?? 0}.png` : null;
          return (
            <BingoSquare
              key={`${card.seed}-${index}`}
              marked={isDaubed(cell)}
              isFree={isFree}
              isWinning={winningIndices.has(index)}
              fs={fs}
              texPath={texPath}
              fallbackTexPath={fallbackTexPath}
              publicTexUrl={publicTexUrl}
              publicFallbackTexUrl={publicFallbackTexUrl}
              preferLatin={preferLatin}
              publicUnknownTexUrl={publicUnknownTexUrl}
              label={label}
              onToggle={() => handleToggleCell(index)}
            />
          );
        })}
      </div>
    </section>
  );
}
