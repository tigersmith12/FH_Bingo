/**
 * Tiny typed localStorage helpers. Storage is injected so the logic is testable
 * without a browser, and every access is guarded — a blocked or full storage
 * must never break the app (settings just don't persist).
 */

export const SETTINGS_KEYS = {
  gameLanguage: 'fh-bingo.settings.gameLanguage',
  /** 'native' (one-click folder picker) or 'manual' (three folder inputs) — remembered per browser. */
  pickerMode: 'fh-bingo.settings.pickerMode',
} as const;
export type SettingKey = (keyof typeof SETTINGS_KEYS) | string;

export type PickerMode = 'native' | 'manual';

/** Anything other than the exact word "manual" means native (the default). */
export function parsePickerMode(value: string | null): PickerMode {
  return value === 'manual' ? 'manual' : 'native';
}

export interface SettingsStorage {
  getItem(key: string): string | null;
  setItem(key: string, value: string): void;
  removeItem(key: string): void;
}

export function browserStorage(): SettingsStorage | null {
  try {
    if (typeof localStorage === 'undefined') return null;
    return localStorage;
  } catch {
    return null;
  }
}

export function readSetting(storage: SettingsStorage | null, key: SettingKey): string | null {
  if (!storage) return null;
  try {
    return storage.getItem(key);
  } catch {
    return null;
  }
}

export function writeSetting(storage: SettingsStorage | null, key: SettingKey, value: string): void {
  if (!storage) return;
  try {
    storage.setItem(key, value);
  } catch {
    // Quota exceeded or storage disabled: the setting simply does not persist.
  }
}

export function clearSetting(storage: SettingsStorage | null, key: SettingKey): void {
  if (!storage) return;
  try {
    storage.removeItem(key);
  } catch {
    // ignore
  }
}
