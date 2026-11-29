import type { CharacterDetail, CharacterRules } from '../../api/characterTypes';

export interface HospitalOption { dv: number; price: number; treats: string[]; left: string[] }

/**
 * The hospital tiers (CP:R p.225) against the open injuries: each tier treats every injury whose Treatment DV
 * is at or below it, for its single price. Tiers that treat nothing are left out.
 */
export function hospitalOptions(detail: CharacterDetail, rules: CharacterRules): HospitalOption[] {
  const open = detail.sheet.injuries.filter((i) => i.status !== 'Healed')
    .map((i) => ({ name: i.name, dv: rules.criticalInjuries.find((d) => d.name === i.name && d.location === i.location)?.treatmentDv ?? 17 }));
  return [...(rules.hospital?.tiers ?? [])]
    .sort((a, b) => a.dv - b.dv)
    .map((tier) => ({
      dv: tier.dv, price: tier.price,
      treats: open.filter((i) => i.dv <= tier.dv).map((i) => i.name),
      left: open.filter((i) => i.dv > tier.dv).map((i) => i.name),
    }))
    .filter((o) => o.treats.length > 0);
}
