import type { HustleRules } from '../../api/characterTypes';

/** The pay column for a Role Ability Rank (below the first band: the first; above the last: the last). */
export function hustleBand(rules: Pick<HustleRules, 'bands'>, rank: number): number {
  const i = rules.bands.findIndex((b) => rank >= b.min && rank <= b.max);
  if (i >= 0) return i;
  return rules.bands.length > 0 && rank < rules.bands[0].min ? 0 : Math.max(0, rules.bands.length - 1);
}
