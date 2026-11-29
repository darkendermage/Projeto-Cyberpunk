import { useState } from 'react';
import { Crosshair } from 'lucide-react';
import { problemMessage, useCharacterRules } from '../../api/characters';
import { useEncounterCommand } from '../../api/encounters';
import type { FighterView } from '../../api/encounterTypes';
import { Button } from '../../components/ui/ui';
import { useToast } from '../../state/ToastContext';
import { t } from '../../i18n';
import { RoleSplitDialog } from '../characters/RoleSplitDialog';
import { awarenessEffects, splitTotal } from '../characters/roleSplit';

const isSolo = (role?: string | null) => role?.toLowerCase() === 'solo';

/**
 * An NPC Solo's Combat Awareness (CP:R p.146): the GM divides the Rank's points here and the server applies them
 * (Precision Attack on the attacks, Spot Weakness, Damage Deflection, Initiative Reaction, Fumble Recovery).
 */
export function NpcAwareness({ fighter, encounterId, className }: { fighter: FighterView; encounterId: number; className?: string }) {
  const toast = useToast();
  const rules = useCharacterRules();
  const command = useEncounterCommand(encounterId);
  const [open, setOpen] = useState(false);
  const rule = rules.data?.roles.find((r) => isSolo(r.id))?.abilityInfo.split;
  if (fighter.kind === 'Pc' || !isSolo(fighter.role) || !rule) return null;
  const rank = Math.max(1, fighter.roleRank ?? 1);
  const split = fighter.combatAwareness ?? {};
  const used = Object.values(split).reduce((a, b) => a + b, 0);
  const effects = awarenessEffects(split, fighter.roundFlags ?? []);

  return (
    <div className={className}>
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 8 }}>
        <strong><Crosshair size={13} aria-hidden /> Combat Awareness · {used}/{splitTotal(rule, rank)} <small>(Solo Rank {rank})</small></strong>
        <Button variant="ghost" disabled={command.isPending} onClick={() => setOpen(true)}
          title={t('Em combate, mudar a divisão gasta uma Ação (CP:R p.146).', 'In a fight, changing the split spends an Action (CP:R p.146).')}>
          {used === 0 ? t('Distribuir', 'Divide') : t('Redistribuir', 'Redistribute')}
        </Button>
      </div>
      {effects.length === 0
        ? <small>{t('Nenhum ponto distribuído: nada é aplicado.', 'No points divided: nothing is applied.')}</small>
        : (
          <ul style={{ margin: '4px 0 0', paddingLeft: 16 }}>
            {effects.map((e) => (
              <li key={e.key}><strong>{e.label} {e.value}</strong> <small>{e.detail}</small>{e.used != null && <small> · {e.used ? t('usado nesta rodada', 'used this Round') : t('disponível', 'ready')}</small>}</li>
            ))}
          </ul>
        )}
      {open && (
        <RoleSplitDialog open onClose={() => setOpen(false)} role="Solo" rank={rank} rule={rule} split={split} busy={command.isPending}
          onSave={(next) => command.mutate({ path: `combatants/${fighter.id}/awareness`, body: { split: next } }, {
            onSuccess: () => { setOpen(false); toast.notify(t('Combat Awareness distribuído.', 'Combat Awareness divided.')); },
            onError: (e) => toast.notify(problemMessage(e), 'error'),
          })} />
      )}
    </div>
  );
}
