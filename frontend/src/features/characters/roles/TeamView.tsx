// The Exec's Team Members (Teamwork, CP:R p.153-157), kept inside the sheet like the garage. Same tab in the table popup.
import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { encounterApi } from '../../../api/encounters';
import { problemMessage } from '../../../api/characters';
import type { CharacterDetail, CharacterRules, ExecData, TeamMember } from '../../../api/characterTypes';
import { Badge, Button, NumberInput, Select } from '../../../components/ui/ui';
import { useToast } from '../../../state/ToastContext';
import { t, tv } from '../../../i18n';
import { openEncounters } from '../../npc-compendium/openEncounters';
import { useSheetViewer } from '../sheetRoll';
import { roleData, roleRank } from './roles';
import { useRoleAction } from './useRoleAction';
import styles from './Roles.module.css';

const STATS = ['INT', 'REF', 'DEX', 'TECH', 'COOL', 'WILL', 'MOVE', 'BODY', 'EMP'];
// CP:R p.79: 10 + 5 x (BODY + WILL) / 2, rounded up
const maxHp = (m: TeamMember) => 10 + 5 * Math.ceil(((m.stats.BODY ?? 0) + (m.stats.WILL ?? 0)) / 2);

export function TeamView({ detail, rules }: { detail: CharacterDetail; rules: CharacterRules }) {
  const e = rules.roleAbilities?.exec;
  const rank = roleRank(detail.sheet, 'Exec');
  const data = roleData<ExecData>(detail.sheet, 'exec', { suitGiven: false, team: [] });
  const { run, busy } = useRoleAction(detail);
  const [job, setJob] = useState(e?.jobs[0]?.id ?? '');
  const [name, setName] = useState('');
  const [row, setRow] = useState<number | null>(null);
  if (!e) return null;
  const slots = Math.max(0, ...e.teamSlots.filter((s) => rank >= s.rank).map((s) => s.count));
  const chosen = e.jobs.find((j) => j.id === job);
  return (
    <div className={styles.stack} style={{ padding: 12 }}>
      <div className={styles.between}>
        <div>
          <h3 style={{ margin: 0 }}>{t('Equipe', 'Team')} · Teamwork Rank {rank}</h3>
          <span className={styles.muted}>{t(`${data.team.length} de ${slots} vaga(s): Rank 3 = 1, Rank 5 = 2, Rank 9 = 3.`, `${data.team.length} of ${slots} slot(s): Rank 3 = 1, Rank 5 = 2, Rank 9 = 3.`)} {e.armorRule ? tv(e.armorRule) : ''} ({e.source})</span>
        </div>
        <Button variant="ghost" disabled={busy || data.team.length === 0} onClick={() => void run('role/exec/end-session', { id: '' }, t('Sessão da equipe encerrada.', 'Team session closed.'))}
          title={t('Sem ganho na sessão: −1; teto de 10; abaixo de 0 o membro sai (CP:R p.154).', 'No gain this session: −1; cap 10; below 0 the member leaves (CP:R p.154).')}>
          {t('Encerrar sessão da equipe', 'Close the team’s session')}
        </Button>
      </div>
      {data.team.length < slots && (
        <div className={styles.card}>
          <span className={styles.label}>{t('Contratar pelo RH', 'Hire through HR')}</span>
          <div className={styles.row}>
            <Select aria-label={t('Função', 'Job')} value={job} onChange={(ev) => setJob(ev.target.value)}>
              {e.jobs.map((j) => <option key={j.id} value={j.id}>{j.label}</option>)}
            </Select>
            <input className={styles.input} value={name} onChange={(ev) => setName(ev.target.value)} placeholder={t('Nome (opcional)', 'Name (optional)')} />
            <span className={styles.small}>{t('Linha do d6', 'd6 row')}</span>
            <NumberInput aria-label={t('Linha do d6', 'd6 row')} className={styles.input} style={{ width: 52 }} min={1} max={6} allowEmpty value={row} onChange={setRow} />
            <Button disabled={busy || !job} onClick={() => void run('role/exec/hire', { job, name: name || null, statRoll: row }, t('Team Member contratado.', 'Team Member hired.')).then((r) => r && setName(''))}>{t('Contratar', 'Hire')}</Button>
          </div>
          {chosen && <span className={styles.muted}>{t('Disfarce', 'Cover')}: {tv(chosen.cover ?? '')} · {tv(chosen.job ?? '')} ({chosen.source})</span>}
        </div>
      )}
      {slots === 0 && <span className={styles.muted}>{t('Team Members chegam no Rank 3 de Teamwork.', 'Team Members come at Teamwork Rank 3.')}</span>}
      {data.team.map((m) => <MemberCard key={m.id} detail={detail} rules={rules} member={m} />)}
    </div>
  );
}

function MemberCard({ detail, rules, member: m }: { detail: CharacterDetail; rules: CharacterRules; member: TeamMember }) {
  const e = rules.roleAbilities!.exec;
  const { run, busy } = useRoleAction(detail);
  const viewer = useSheetViewer();
  const toast = useToast();
  const [change, setChange] = useState(e.gains[0]?.id ?? '');
  const [hp, setHp] = useState<number | null>(m.hp ?? maxHp(m));
  const [fight, setFight] = useState<number | null>(null);
  const fights = useQuery({ queryKey: ['encounters'], queryFn: encounterApi.list, enabled: !viewer.player });
  const open = openEncounters(fights.data ?? []);
  const job = e.jobs.find((j) => j.id === m.job);
  const all = [...e.gains, ...e.losses];
  const picked = all.find((x) => x.id === change);
  const levels = Object.entries(m.skills).reduce<Record<number, string[]>>((acc, [k, v]) => ({ ...acc, [v]: [...(acc[v] ?? []), k] }), {});
  const toFight = async () => {
    const id = fight ?? open[0]?.id;
    if (!id) return;
    try {
      const enc = await encounterApi.get(id);
      await encounterApi.command(id, 'combatants', { version: enc.version, side: 'Ally', teamMember: { characterId: detail.id, memberId: m.id } });
      toast.notify(t(`${m.name} entrou no combate.`, `${m.name} joined the fight.`));
    } catch (err) {
      toast.notify(problemMessage(err), 'error');
    }
  };
  return (
    <section className={styles.card}>
      <div className={styles.between}>
        <div>
          <b>{m.name}</b> <span className={styles.muted}>{job?.label} · {t('linha', 'row')} {m.roll}</span>
          {m.lost && <> <Badge tone="red">{t('saiu', 'gone')}</Badge></>}
        </div>
        <span className={styles.row}>
          <span className={styles.label}>Loyalty</span>
          <b className={m.loyalty <= 0 ? styles.bad : m.loyalty >= 7 ? styles.ok : styles.cyan}>{m.loyalty}</b>
          {m.gainedThisSession && <span className={styles.muted}>{t('(ganhou nesta sessão)', '(gained this session)')}</span>}
        </span>
      </div>
      <div className={styles.stats}>{STATS.map((s) => <span key={s}>{s}<b>{m.stats[s] ?? '—'}</b></span>)}</div>
      <div className={styles.small}>
        {Object.keys(levels).sort((a, b) => Number(b) - Number(a)).map((lvl) => <div key={lvl}><span className={styles.label}>+{lvl}</span> {levels[Number(lvl)].join(', ')}</div>)}
        <div><span className={styles.label}>Cyberware</span> {m.cyberware.join(', ')}</div>
        <div><span className={styles.label}>{t('Equipamento', 'Gear')}</span> {m.gear.join(', ')}</div>
      </div>
      {!m.lost && (
        <>
          <div className={styles.row}>
            <span className={styles.small}>HP</span>
            <NumberInput aria-label="HP" className={styles.input} style={{ width: 56 }} min={0} max={maxHp(m)} value={hp} onChange={setHp} />
            <span className={styles.muted}>/ {maxHp(m)}</span>
            <Button variant="ghost" disabled={busy || hp === (m.hp ?? maxHp(m))} onClick={() => void run('role/exec/member', { memberId: m.id, hp })}>{t('Salvar HP', 'Save HP')}</Button>
            <Button disabled={busy} onClick={() => void run('role/exec/loyalty-save', { memberId: m.id })}
              title={t('1d6 abaixo da Loyalty atual (CP:R p.154)', '1d6 under the current Loyalty (CP:R p.154)')}>{t('Loyalty Save (dar uma tarefa)', 'Loyalty Save (give a task)')}</Button>
          </div>
          <div className={styles.row}>
            <Select aria-label="Loyalty" value={change} onChange={(ev) => setChange(ev.target.value)}>
              <optgroup label={t('Ganhos', 'Gains')}>{e.gains.map((g) => <option key={g.id} value={g.id}>+{g.value} · {tv(g.label)}</option>)}</optgroup>
              <optgroup label={t('Perdas', 'Losses')}>{e.losses.map((g) => <option key={g.id} value={g.id}>{g.value} · {tv(g.label)}</option>)}</optgroup>
            </Select>
            <Button disabled={busy || !picked} onClick={() => picked && void run('role/exec/loyalty', { memberId: m.id, delta: picked.value, reason: tv(picked.label) })}>{t('Aplicar', 'Apply')}</Button>
          </div>
          {!viewer.player && open.length > 0 && (
            <div className={styles.row}>
              <Select aria-label={t('Combate', 'Fight')} value={fight ?? open[0].id} onChange={(ev) => setFight(Number(ev.target.value))}>
                {open.map((f) => <option key={f.id} value={f.id}>{f.name}</option>)}
              </Select>
              <Button variant="ghost" onClick={() => void toFight()}>{t('Levar ao combate', 'Bring to the fight')}</Button>
            </div>
          )}
        </>
      )}
      <div className={styles.row}>
        {m.lost && <Button disabled={busy} onClick={() => void run('role/exec/replace', { memberId: m.id }, t('O RH mandou um substituto.', 'HR sent a replacement.'))}>{t(`Repor pelo RH (${e.replacementFee.value} eb, Loyalty 1)`, `HR replacement (${e.replacementFee.value} eb, Loyalty 1)`)}</Button>}
        <Button variant="ghost" disabled={busy} onClick={() => { if (window.confirm(t(`Tirar ${m.name} da equipe?`, `Remove ${m.name} from the team?`))) void run('role/exec/dismiss', { memberId: m.id }); }}>{t('Dispensar', 'Dismiss')}</Button>
      </div>
    </section>
  );
}
