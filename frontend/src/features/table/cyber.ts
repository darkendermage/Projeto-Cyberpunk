import type { AreaEffectRule } from '../../api/encounterTypes';
import { t, tv } from '../../i18n';

/** Hazards an implant makes a fighter immune to (character-rules.json cyberwareEffects hazards). */
export const HAZARD_LABEL: Record<string, () => string> = {
  flash: () => t('clarões', 'flashes'),
  sound: () => t('barulho', 'loud noise'),
  teargas: () => t('gás lacrimogêneo', 'teargas'),
  gas: () => t('gases inalados', 'inhaled gas'),
  fire: () => t('fogo', 'fire'),
};

export const hazardList = (list: string[] | null | undefined) => (list ?? []).map((h) => HAZARD_LABEL[h]?.() ?? h).join(', ');

/** What each target rolls and what a failure costs, from the rule (CP:R p.345-346). */
export function describeArea(rule: AreaEffectRule): string {
  const parts: string[] = [];
  if (rule.dv != null && rule.skill) parts.push(t(`${rule.stat} + ${rule.skill} + 1d10 contra DV${rule.dv}`, `${rule.stat} + ${rule.skill} + 1d10 vs DV${rule.dv}`));
  if (rule.injuries.length) parts.push(rule.injuries.map((i) => tv(i.name)).join(' + '));
  if (rule.conditions.length) parts.push(rule.conditions.join(' + '));
  if (rule.damage) parts.push(t(`${rule.damage} direto no HP`, `${rule.damage} straight to HP`));
  if (rule.disable) parts.push(t(`${rule.disable} cyberwares desligados`, `${rule.disable} implants knocked out`));
  if (rule.ignite) parts.push(t('pega fogo', 'catches fire'));
  if (rule.rounds) parts.push(t(`por ${rule.rounds} rodadas (1 minuto)`, `for ${rule.rounds} Rounds (1 minute)`));
  return parts.join(' · ');
}

/** The hazards of a rule (the whole effect's and each injury's) a fighter is immune to. */
export function immuneHazards(rule: AreaEffectRule | undefined, hazards: string[] | null | undefined): string[] {
  if (!rule) return [];
  return [rule.immune, ...rule.injuries.map((i) => i.immune)].filter((h): h is string => !!h && (hazards ?? []).includes(h));
}
