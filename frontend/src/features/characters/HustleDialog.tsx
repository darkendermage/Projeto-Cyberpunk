// The Hustle (CP:R p.381-385): a free week of side work. 1d6 on the Role's table, the Role Ability Rank picks
// the column, the pay goes to the balance. In the table's popup the result also goes to the chat.
import { useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { characterApi, characterKeys, problemMessage, useStoreCharacter } from '../../api/characters';
import type { CharacterDetail, CharacterRules, HustleResult } from '../../api/characterTypes';
import { Button, Modal, NumberInput, Segmented, Select } from '../../components/ui/ui';
import { formatEb } from '../../lib/format';
import { useToast } from '../../state/ToastContext';
import { t, tv } from '../../i18n';
import { hustleBand } from './hustle';
import { useSheetRoll } from './sheetRoll';
import styles from './Characters.module.css';
import own from './Hustle.module.css';

export function HustleButton({ detail, rules, busy }: { detail: CharacterDetail; rules: CharacterRules; busy: boolean }) {
  const [open, setOpen] = useState(false);
  if (!rules.hustle || detail.sheet.roles.length === 0) return null;
  const finalized = detail.sheet.creation.finalized;
  return (
    <>
      <button type="button" className={styles.linkButton} disabled={!finalized || busy} onClick={() => setOpen(true)}
        title={finalized ? t('Uma semana livre de bicos da Role', 'A free week of side work for the Role') : t('Conclua a criação primeiro', 'Finish creation first')}>
        {t('Fazer um Hustle (side gig)', 'Do a Hustle (side gig)')}
      </button>
      {open && <HustleDialog detail={detail} rules={rules} onClose={() => setOpen(false)} />}
    </>
  );
}

function HustleDialog({ detail, rules, onClose }: { detail: CharacterDetail; rules: CharacterRules; onClose: () => void }) {
  const hustle = rules.hustle!;
  const client = useQueryClient();
  const store = useStoreCharacter();
  const toast = useToast();
  const table = useSheetRoll();
  const roles = detail.sheet.roles.filter((r) => hustle.roles.some((h) => h.role.toLowerCase() === r.role.toLowerCase()));
  const [role, setRole] = useState(roles[0]?.role ?? '');
  const [mode, setMode] = useState<'server' | 'typed'>('server');
  const [typed, setTyped] = useState<number | null>(null);
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<HustleResult | null>(null);

  const current = roles.find((r) => r.role === role);
  const rows = hustle.roles.find((h) => h.role.toLowerCase() === role.toLowerCase());
  const band = current ? hustleBand(hustle, current.rank) : 0;
  const ready = !!current && (mode === 'server' || (typed != null && typed >= 1 && typed <= hustle.die));

  const submit = async () => {
    if (!ready) return;
    setBusy(true);
    try {
      const version = client.getQueryData<CharacterDetail>(characterKeys.detail(detail.id))?.version ?? detail.version;
      const r = await characterApi.hustle(detail.id, { version, role, roll: mode === 'typed' ? typed : null, toTable: table != null });
      store(r.character);
      setResult(r.result);
      toast.notify(t(`Hustle: +${formatEb(r.result.pay)} eb.`, `Hustle: +${formatEb(r.result.pay)} eb.`));
    } catch (e) {
      toast.notify(problemMessage(e), 'error');
    } finally {
      setBusy(false);
    }
  };

  return (
    <Modal open onClose={onClose} title={t('Hustle: uma semana de bicos', 'Hustle: a week of side work')}>
      <div className={own.form}>
        <p className={styles.small}>
          {t(`Com ${hustle.days} dias livres o personagem trabalha na própria Role: rola 1d${hustle.die} na tabela e o Rank da Role Ability escolhe a coluna. O valor entra no saldo.`,
            `With ${hustle.days} free days the character works their Role: roll 1d${hustle.die} on the table and the Role Ability Rank picks the column. The pay goes to the balance.`)}
          {hustle.note && <> {hustle.note}</>}
        </p>
        <div className={styles.row}>
          {roles.length > 1 && (
            <Select aria-label="Role" value={role} onChange={(e) => { setRole(e.target.value); setResult(null); }}>
              {roles.map((r) => <option key={r.role} value={r.role}>{r.role} (Rank {r.rank})</option>)}
            </Select>
          )}
          {roles.length === 1 && current && <b>{current.role} · Rank {current.rank}</b>}
          <Segmented value={mode} onChange={setMode} ariaLabel={t('Como rolar', 'How to roll')}
            options={[{ value: 'server', label: t('Rolar aqui', 'Roll here') }, { value: 'typed', label: t('Já rolei', 'Already rolled') }]} />
          {mode === 'typed' && (
            <NumberInput aria-label={t('Resultado do d6', 'd6 result')} className={styles.input} style={{ width: 64 }} min={1} max={hustle.die} allowEmpty value={typed} onChange={setTyped} />
          )}
        </div>
        {rows && (
          <table className={own.table}>
            <thead>
              <tr>
                <th>d{hustle.die}</th>
                <th>{t('O que fez na semana', 'What you did that week')}</th>
                {hustle.bands.map((b, i) => (
                  <th key={i} className={`${own.money} ${i === band ? own.current : ''}`}>Rank {b.min}–{b.max}</th>
                ))}
              </tr>
            </thead>
            <tbody>
              {rows.rows.map((row) => (
                <tr key={row.roll} className={result?.roll === row.roll && result.role === role ? own.rolled : undefined}>
                  <td>{row.roll}</td>
                  <td>{tv(row.text)}</td>
                  {row.pay.map((p, i) => <td key={i} className={`${own.money} ${i === band ? own.current : ''}`}>{formatEb(p)}</td>)}
                </tr>
              ))}
            </tbody>
          </table>
        )}
        {result && (
          <div className={own.result} role="status">
            <b>d{hustle.die} = {result.roll}:</b> {tv(result.text)} <b className={styles.green}>+{formatEb(result.pay)} eb</b>
            {table && <div className={styles.source}>{t('Resultado enviado ao chat da mesa.', 'Result sent to the table chat.')}</div>}
          </div>
        )}
        <p className={styles.source}>{rows?.source ?? hustle.source}</p>
        <div className={styles.row}>
          <Button variant="primary" disabled={busy || !ready} onClick={() => void submit()}>
            {result ? t('Outra semana', 'Another week') : t('Fazer o Hustle', 'Do the Hustle')}
          </Button>
          <Button variant="ghost" onClick={onClose}>{t('Fechar', 'Close')}</Button>
        </div>
      </div>
    </Modal>
  );
}
