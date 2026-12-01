import { describe, expect, it } from 'vitest';
import { hustleBand } from './hustle';

const rules = { bands: [{ min: 1, max: 4 }, { min: 5, max: 7 }, { min: 8, max: 10 }] };

describe('hustleBand', () => {
  it('picks the column of the Role Ability Rank (CP:R p.382)', () => {
    expect(hustleBand(rules, 4)).toBe(0);
    expect(hustleBand(rules, 5)).toBe(1);
    expect(hustleBand(rules, 10)).toBe(2);
  });

  it('clamps ranks outside the table', () => {
    expect(hustleBand(rules, 0)).toBe(0);
    expect(hustleBand(rules, 12)).toBe(2);
  });
});
