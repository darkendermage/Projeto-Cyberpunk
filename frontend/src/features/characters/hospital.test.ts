import { describe, expect, it } from 'vitest';
import type { CharacterDetail, CharacterRules } from '../../api/characterTypes';
import { hospitalOptions } from './hospital';

const rules = {
  criticalInjuries: [
    { location: 'Body', name: 'Broken Arm', treatmentDv: 13 },
    { location: 'Body', name: 'Collapsed Lung', treatmentDv: 15 },
    { location: 'Head', name: 'Lost Eye', treatmentDv: 17 },
  ],
  hospital: { tiers: [{ dv: 17, price: 1000 }, { dv: 15, price: 500 }, { dv: 13, price: 100 }, { dv: 10, price: 50 }], source: 'CP:R p.225' },
} as unknown as CharacterRules;

const detail = (injuries: { name: string; location: string; status: string }[]) =>
  ({ sheet: { injuries } }) as unknown as CharacterDetail;

describe('hospitalOptions', () => {
  it('treats every injury at or below the tier paid', () => {
    const options = hospitalOptions(detail([
      { name: 'Broken Arm', location: 'Body', status: 'Active' },
      { name: 'Collapsed Lung', location: 'Body', status: 'QuickFixed' },
      { name: 'Lost Eye', location: 'Head', status: 'Healed' },
    ]), rules);
    expect(options.map((o) => o.dv)).toEqual([13, 15, 17]);
    expect(options[0]).toEqual({ dv: 13, price: 100, treats: ['Broken Arm'], left: ['Collapsed Lung'] });
    expect(options[1].treats).toEqual(['Broken Arm', 'Collapsed Lung']);
  });

  it('offers nothing without open injuries', () => {
    expect(hospitalOptions(detail([]), rules)).toEqual([]);
  });
});
