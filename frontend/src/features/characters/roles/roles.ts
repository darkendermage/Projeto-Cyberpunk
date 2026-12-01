import type { CharacterSheet } from '../../../api/characterTypes';
import { t } from '../../../i18n';

export const DAY = 86400;

/** The band holding the Rank; below the first = first, above the last = last (same rule as the server). */
export function band<T extends { min: number; max: number }>(bands: readonly T[], rank: number): T | undefined {
  if (bands.length === 0) return undefined;
  return bands.find((b) => rank >= b.min && rank <= b.max) ?? (rank < bands[0].min ? bands[0] : bands[bands.length - 1]);
}

/** The Rank of one of the character's Roles, 0 when they don't have it. */
export const roleRank = (sheet: Pick<CharacterSheet, 'roles'>, role: string) =>
  sheet.roles.find((r) => r.role.toLowerCase() === role.toLowerCase())?.rank ?? 0;

/** Typed Role data out of sheet.roleData, with defaults for a sheet that never used it. */
export function roleData<T extends object>(sheet: Pick<CharacterSheet, 'roleData'>, key: string, empty: T): T {
  const raw = sheet.roleData?.[key];
  return raw && typeof raw === 'object' ? { ...empty, ...(raw as Partial<T>) } : empty;
}

/** Campaign time as "Dia 3 · 14:05". */
export function clockLabel(seconds: number): string {
  const day = Math.floor(seconds / DAY) + 1;
  const rest = seconds % DAY;
  const h = Math.floor(rest / 3600);
  const m = Math.floor((rest % 3600) / 60);
  return `${t('Dia', 'Day')} ${day} · ${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}`;
}

/** What is left, compact: "6d 2h", "45min", "12s"; zero or less = "0s". */
export function remainingLabel(seconds: number): string {
  if (seconds <= 0) return '0s';
  const d = Math.floor(seconds / DAY);
  const h = Math.floor((seconds % DAY) / 3600);
  const m = Math.floor((seconds % 3600) / 60);
  const s = seconds % 60;
  if (d > 0) return h > 0 ? `${d}d ${h}h` : `${d}d`;
  if (h > 0) return m > 0 ? `${h}h ${m}min` : `${h}h`;
  if (m > 0) return `${m}min`;
  return `${s}s`;
}

/** Share of the time still left, 0..1, for the countdown ring. */
export function remainingShare(startedAt: number, expiresAt: number, now: number): number {
  const total = expiresAt - startedAt;
  if (total <= 0) return 0;
  return Math.max(0, Math.min(1, (expiresAt - now) / total));
}
