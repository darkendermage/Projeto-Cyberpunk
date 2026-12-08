import { describe, expect, it } from 'vitest';
import type { AreaEffectRule } from '../../api/encounterTypes';
import { describeArea, hazardList, immuneHazards } from './cyber';

const flashbang: AreaEffectRule = {
  id: 'flashbang', label: 'Flashbang', skill: 'resist-torture-drugs', stat: 'WILL', dv: 15, rounds: 20,
  injuries: [{ name: 'Damaged Eye', location: 'Head', immune: 'flash' }, { name: 'Damaged Ear', location: 'Head', immune: 'sound' }],
  conditions: [], damage: null, disable: 0, ignite: null, immune: null, cyber: false, source: 'CP:R p.346', note: null,
};

describe('area effects', () => {
  it('reads the check, the injuries and the minute', () => {
    expect(describeArea(flashbang)).toBe('WILL + resist-torture-drugs + 1d10 vs DV15 · Damaged Eye + Damaged Ear · for 20 Rounds (1 minute)');
  });

  it('lists only the hazards of that effect the fighter is immune to', () => {
    expect(immuneHazards(flashbang, ['flash', 'gas'])).toEqual(['flash']);
    expect(immuneHazards(flashbang, null)).toEqual([]);
    expect(immuneHazards({ ...flashbang, immune: 'teargas', injuries: [] }, ['teargas'])).toEqual(['teargas']);
  });

  it('names the hazards', () => {
    expect(hazardList(['flash', 'fire', 'odd'])).toBe('flashes, fire, odd');
  });
});
