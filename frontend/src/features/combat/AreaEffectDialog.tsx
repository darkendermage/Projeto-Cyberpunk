import { useState } from 'react';
import type { AreaEffectRule, FighterView } from '../../api/encounterTypes';
import { Button, Checkbox, Field, Modal, Select } from '../../components/ui/ui';
import { describeArea, HAZARD_LABEL, immuneHazards as immuneTo } from '../table/cyber';
import { t, tv } from '../../i18n';
import styles from './Combat.module.css';

const STACK = { display: 'grid', gap: 8 } as const;

/** Flashbang, Teargas, EMP, Sleep, Poison... on the chosen fighters: each rolls, the immune skip it (CP:R p.345-346). */
export function AreaEffectDialog({ open, onClose, rules, fighters, busy, onRun }: {
  open: boolean; onClose: () => void; rules: AreaEffectRule[]; fighters: Pick<FighterView, 'id' | 'name' | 'dead' | 'hazards'>[]; busy: boolean;
  onRun: (effect: string, targetIds: string[], source: string | null) => void;
}) {
  const choices = rules.filter((r) => !r.cyber);
  const [effect, setEffect] = useState(choices[0]?.id ?? '');
  const [picked, setPicked] = useState<string[]>([]);
  const [source, setSource] = useState('');
  const rule = choices.find((r) => r.id === effect);
  const alive = fighters.filter((f) => !f.dead);
  const toggle = (id: string, on: boolean) => setPicked((p) => (on ? [...p, id] : p.filter((x) => x !== id)));
  const immuneHazards = (f: Pick<FighterView, 'hazards'>) => immuneTo(rule, f.hazards);
  return (
    <Modal open={open} onClose={onClose} title={t('Efeito em área', 'Area effect')}>
      <div style={STACK}>
        <Field label={t('Efeito', 'Effect')} htmlFor="area-effect">
          <Select id="area-effect" value={effect} onChange={(e) => setEffect(e.target.value)}>
            {choices.map((r) => <option key={r.id} value={r.id}>{tv(r.label)}</option>)}
          </Select>
        </Field>
        {rule && <p className={styles.muted}>{describeArea(rule)}{rule.source ? ` (${rule.source.split(' (')[0]})` : ''}{rule.note ? ` — ${tv(rule.note)}` : ''}</p>}
        <Field label={t('Origem (opcional)', 'Source (optional)')} htmlFor="area-source">
          <input id="area-source" value={source} maxLength={60} placeholder={t('Granada do segurança', 'The guard\'s grenade')} onChange={(e) => setSource(e.target.value)} />
        </Field>
        <span className={styles.muted}>{t('Quem foi atingido', 'Who was hit')}</span>
        <div style={STACK}>
          {alive.map((f) => {
            const immune = immuneHazards(f);
            return (
              <Checkbox key={f.id} checked={picked.includes(f.id)} onChange={(on) => toggle(f.id, on)}
                label={immune.length ? `${f.name} — ${t('imune', 'immune')}: ${immune.map((h) => HAZARD_LABEL[h]?.() ?? h).join(', ')}` : f.name} />
            );
          })}
        </div>
        <div className={styles.row}>
          <Button variant="primary" disabled={busy || !rule || picked.length === 0}
            onClick={() => { onRun(effect, picked, source.trim() || null); setPicked([]); onClose(); }}>
            {t('Aplicar', 'Apply')}
          </Button>
          <Button variant="ghost" onClick={onClose}>{t('Cancelar', 'Cancel')}</Button>
        </div>
      </div>
    </Modal>
  );
}
