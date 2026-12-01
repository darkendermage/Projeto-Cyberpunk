import { useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { Clock } from 'lucide-react';
import { gameClockKey, problemMessage, useGameClock } from '../../api/characters';
import type { GameClock } from '../../api/characterTypes';
import { tableApi } from '../../api/table';
import { Button } from '../../components/ui/ui';
import { useToast } from '../../state/ToastContext';
import { t } from '../../i18n';
import { clockLabel } from '../characters/roles/roles';
import styles from './GameClock.module.css';

// a Round of combat is 3 seconds (CP:R p.126); ending a Round moves the clock by itself
const STEPS: { label: string; seconds: number }[] = [
  { label: t('+1 rodada', '+1 Round'), seconds: 3 },
  { label: '+1 min', seconds: 60 },
  { label: '+1 h', seconds: 3600 },
  { label: '+8 h', seconds: 8 * 3600 },
  { label: t('+1 dia', '+1 day'), seconds: 86400 },
  { label: t('+1 semana', '+1 week'), seconds: 7 * 86400 },
];

/** The campaign clock: effects and cooldowns on the sheets count down on it. The GM moves it; players only read it. */
export function GameClockBar({ gm }: { gm: boolean }) {
  const clock = useGameClock();
  const client = useQueryClient();
  const toast = useToast();
  const [busy, setBusy] = useState(false);
  const move = async (seconds: number) => {
    setBusy(true);
    try {
      client.setQueryData<GameClock>(gameClockKey, await tableApi.moveClock({ advance: seconds }));
    } catch (e) {
      toast.notify(problemMessage(e), 'error');
    } finally {
      setBusy(false);
    }
  };
  return (
    <div className={styles.bar} title={t('Relógio da campanha: os efeitos das fichas (Stim, Antibiotic...) contam por ele; cada rodada de combate anda 3 segundos.', 'Campaign clock: sheet effects (Stim, Antibiotic...) count on it; each combat Round moves it 3 seconds.')}>
      <Clock size={14} />
      <b className={styles.time}>{clockLabel(clock.data?.seconds ?? 0)}</b>
      {gm && STEPS.map((s) => <Button key={s.seconds} variant="ghost" disabled={busy} onClick={() => void move(s.seconds)}>{s.label}</Button>)}
    </div>
  );
}
