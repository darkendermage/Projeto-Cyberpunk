import { describe, expect, it } from 'vitest';
import { band, clockLabel, remainingLabel, remainingShare, roleData, roleRank } from './roles';

describe('role helpers', () => {
  const bands = [{ min: 1, max: 2, v: 'a' }, { min: 3, max: 4, v: 'b' }, { min: 5, max: 10, v: 'c' }];

  it('picks the band of the Rank and clamps outside', () => {
    expect(band(bands, 3)?.v).toBe('b');
    expect(band(bands, 0)?.v).toBe('a');
    expect(band(bands, 12)?.v).toBe('c');
    expect(band([], 3)).toBeUndefined();
  });

  it('reads Rank and Role data with defaults', () => {
    const sheet = { roles: [{ role: 'Medtech', rank: 4 }], roleData: { medtech: { known: ['stim'] } } } as never;
    expect(roleRank(sheet, 'medtech')).toBe(4);
    expect(roleRank(sheet, 'Fixer')).toBe(0);
    expect(roleData(sheet, 'medtech', { known: [] as string[], doses: {} })).toEqual({ known: ['stim'], doses: {} });
  });

  it('formats the campaign clock and what is left', () => {
    expect(clockLabel(0)).toBe('Day 1 · 00:00');
    expect(clockLabel(86400 + 3600 * 14 + 300)).toBe('Day 2 · 14:05');
    expect(remainingLabel(3600)).toBe('1h');
    expect(remainingLabel(7 * 86400 - 3600)).toBe('6d 23h');
    expect(remainingLabel(45 * 60)).toBe('45min');
    expect(remainingLabel(-5)).toBe('0s');
  });

  it('shrinks the ring as the clock moves', () => {
    expect(remainingShare(0, 3600, 0)).toBe(1);
    expect(remainingShare(0, 3600, 1800)).toBe(0.5);
    expect(remainingShare(0, 3600, 9999)).toBe(0);
  });
});
