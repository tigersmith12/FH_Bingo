import type { Card, CardCell, CardScope } from '../domain/types.ts';

export type CardSize = 3 | 4 | 5 | 6 | 7;

function isValidCardSize(size: unknown): size is CardSize {
  return typeof size === 'number' && Number.isInteger(size) && size >= 3 && size <= 9;
}

export const CARD_STORAGE_KEYS = {
  currentCard: 'fh_bingo.current_card.v1',
  cardSettings: 'fh_bingo.card_settings.v1',
} as const;

export interface SavedCardSettings {
  readonly size: CardSize;
  readonly scopeKind: 'global' | 'map' | 'multi-map';
  readonly mapId: number | null;
  readonly selectedMapIds?: readonly number[];
  readonly includeSizes?: boolean;
  readonly preferLatin?: boolean;
}

function defaultStorage(): Storage | null {
  try {
    return typeof localStorage !== 'undefined' ? localStorage : null;
  } catch {
    return null;
  }
}

function isValidCell(raw: unknown): raw is CardCell {
  if (!raw || typeof raw !== 'object') return false;
  const r = raw as Record<string, unknown>;
  const validSpecies = r.speciesId === null || (typeof r.speciesId === 'number' && Number.isInteger(r.speciesId) && r.speciesId > 0);
  return validSpecies && typeof r.marked === 'boolean';
}

function isValidScope(raw: unknown): raw is CardScope {
  if (!raw || typeof raw !== 'object') return false;
  const r = raw as Record<string, unknown>;
  if (r.kind === 'global') return true;
  if (r.kind === 'map') return typeof r.mapId === 'number' && Number.isInteger(r.mapId);
  if (r.kind === 'custom') return Array.isArray(r.speciesIds) && r.speciesIds.every((id) => typeof id === 'number');
  return false;
}

export function parseSavedCard(raw: unknown): Card | null {
  if (!raw || typeof raw !== 'object') return null;
  const r = raw as Record<string, unknown>;
  if (r.version !== 1) return null;
  if (typeof r.seed !== 'number' || !Number.isFinite(r.seed)) return null;
  if (!r.settings || typeof r.settings !== 'object') return null;
  const s = r.settings as Record<string, unknown>;
  if (typeof s.size !== 'number' || !isValidCardSize(s.size)) return null;
  if (!isValidScope(s.scope)) return null;
  if (!Array.isArray(r.cells) || r.cells.length !== s.size * s.size) return null;
  if (!r.cells.every(isValidCell)) return null;
  return raw as Card;
}

export function loadCard(storage: Storage | null = defaultStorage()): Card | null {
  if (!storage) return null;
  try {
    const raw = storage.getItem(CARD_STORAGE_KEYS.currentCard);
    if (!raw) return null;
    const parsed = parseSavedCard(JSON.parse(raw));
    if (!parsed) {
      storage.removeItem(CARD_STORAGE_KEYS.currentCard);
      return null;
    }
    return parsed;
  } catch {
    try {
      storage.removeItem(CARD_STORAGE_KEYS.currentCard);
    } catch {
      // ignore
    }
    return null;
  }
}

export function saveCard(card: Card, storage: Storage | null = defaultStorage()): void {
  if (!storage) return;
  try {
    storage.setItem(CARD_STORAGE_KEYS.currentCard, JSON.stringify(card));
  } catch {
    // ignore quota / privacy mode errors
  }
}

export function clearCard(storage: Storage | null = defaultStorage()): void {
  if (!storage) return;
  try {
    storage.removeItem(CARD_STORAGE_KEYS.currentCard);
  } catch {
    // ignore
  }
}

export function loadCardSettings(storage: Storage | null = defaultStorage()): SavedCardSettings | null {
  if (!storage) return null;
  try {
    const raw = storage.getItem(CARD_STORAGE_KEYS.cardSettings);
    if (!raw) return null;
    const r = JSON.parse(raw) as Record<string, unknown>;
    if (!r || typeof r !== 'object') return null;
    if (typeof r.size !== 'number' || !isValidCardSize(r.size)) return null;
    if (r.scopeKind !== 'global' && r.scopeKind !== 'map' && r.scopeKind !== 'multi-map') return null;
    const mapId = r.mapId === null ? null : typeof r.mapId === 'number' && Number.isInteger(r.mapId) ? r.mapId : null;
    const selectedMapIds = Array.isArray(r.selectedMapIds)
      ? r.selectedMapIds.filter((id): id is number => typeof id === 'number' && Number.isInteger(id))
      : undefined;
    const includeSizes = typeof r.includeSizes === 'boolean' ? r.includeSizes : undefined;
    const preferLatin = typeof r.preferLatin === 'boolean' ? r.preferLatin : undefined;
    return {
      size: r.size,
      scopeKind: r.scopeKind,
      mapId,
      ...(selectedMapIds !== undefined ? { selectedMapIds } : {}),
      ...(includeSizes !== undefined ? { includeSizes } : {}),
      ...(preferLatin !== undefined ? { preferLatin } : {}),
    };
  } catch {
    return null;
  }
}

export function saveCardSettings(settings: SavedCardSettings, storage: Storage | null = defaultStorage()): void {
  if (!storage) return;
  try {
    storage.setItem(CARD_STORAGE_KEYS.cardSettings, JSON.stringify(settings));
  } catch {
    // ignore
  }
}
