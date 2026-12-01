import { useState } from 'react';
import { Timer } from 'lucide-react';
import { useGameClock } from '../../../api/characters';
import type { CharacterDetail } from '../../../api/characterTypes';
import { Button, NumberInput } from '../../../components/ui/ui';
import { t, tv } from '../../../i18n';
import { SheetPanel } from '../CharacterUi';
import { Countdown } from './Countdown';
import { clockLabel, remainingLabel } from './roles';
import { useRoleAction } from './useRoleAction';
import styles from './Roles.module.css';

const COOLDOWN_LABEL: Record<string, string> = { 'pharma:speedheal': 'Speedheal', 'pharma:stim': 'Stim', 'pharma:surge': 'Surge' };

/** Effects with a duration and "once a day" waits, counting down on the campaign clock; natural rest (CP:R p.222-223). */
export function EffectsPanel({ detail }: { detail: CharacterDetail }) {
  const clock = useGameClock();
  const now = clock.data?.seconds ?? 0;
  const { run, busy } = useRoleAction(detail);
  const [days, setDays] = useState<number | null>(1);
  const effects = detail.sheet.effects ?? [];
  const cooldowns = Object.entries(detail.sheet.cooldowns ?? {}).filter(([, until]) => until > now);
  const hurt = detail.report.health.currentHp < detail.report.health.maxHp;
  if (!detail.sheet.creation.finalized) return null;
  return (
    <SheetPanel title={t('Efeitos e descanso', 'Effects and rest')} icon={<Timer size={16} />}
      actions={<span className={styles.clock} title={t('Relógio da campanha (o mestre avança na mesa)', 'Campaign clock (the GM moves it at the table)')}>{clockLabel(now)}</span>}>
      {effects.length === 0 && cooldowns.length === 0 && <span className={styles.muted}>{t('Nenhum efeito ativo.', 'No active effects.')}</span>}
      <ul className={styles.list}>
        {effects.map((e) => (
          <li key={e.id} className={styles.effect}>
            <Countdown startedAt={e.startedAt} expiresAt={e.expiresAt} now={now} />
            <div className={styles.grow}>
              <b>{e.label}</b>{e.from && <span className={styles.muted}> · {e.from}</span>}
              <div className={styles.muted}>{e.note ? tv(e.note) : ''} {t('Faltam', 'Left:')} {remainingLabel(e.expiresAt - now)}.</div>
            </div>
          </li>
        ))}
        {cooldowns.map(([key, until]) => (
          <li key={key} className={styles.muted}>{COOLDOWN_LABEL[key] ?? key}: {t('de novo em', 'again in')} {remainingLabel(until - now)}</li>
        ))}
      </ul>
      {hurt && (
        <div className={styles.row}>
          <NumberInput aria-label={t('Dias de descanso', 'Days of rest')} className={styles.input} style={{ width: 56 }} min={1} max={60} value={days} onChange={setDays} />
          <Button variant="ghost" disabled={busy || !days} onClick={() => void run('rest', { days }, t('Descanso registrado.', 'Rest recorded.'))}>
            {t('Descansar (cura natural)', 'Rest (natural healing)')}
          </Button>
          <span className={styles.muted}>{t('BODY por dia completo de descanso, +2 com Antibiotic (CP:R p.150, 222–223).', 'BODY per full day of rest, +2 with Antibiotic (CP:R p.150, 222–223).')}</span>
        </div>
      )}
    </SheetPanel>
  );
}
