// The Role Abilities with mechanics (CP:R p.144-162), one panel per Role of the character. Lives on the Character tab, so
// the table's sheet popup shows the same panels (rolls go to the table chat there).
import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Star } from 'lucide-react';
import { characterApi, characterKeys, problemMessage, useGameClock } from '../../../api/characters';
import type {
  CharacterDetail, CharacterRules, ExecData, FixerData, MediaData, MedtechData, RockerboyData, RoleAbilityRules,
} from '../../../api/characterTypes';
import { Badge, Button, Checkbox, NumberInput, Select } from '../../../components/ui/ui';
import { formatEb } from '../../../lib/format';
import { useToast } from '../../../state/ToastContext';
import { t, tv } from '../../../i18n';
import { SheetPanel } from '../CharacterUi';
import { useSheetRoll, useSheetViewer } from '../sheetRoll';
import { band, DAY, remainingLabel, roleData } from './roles';
import { useRoleAction } from './useRoleAction';
import styles from './Roles.module.css';

type PanelProps = { detail: CharacterDetail; rules: RoleAbilityRules; rank: number };

const PANELS: Record<string, (p: PanelProps) => React.ReactNode> = {
  rockerboy: (p) => <RockerboyPanel {...p} />,
  media: (p) => <MediaPanel {...p} />,
  exec: (p) => <ExecPanel {...p} />,
  lawman: (p) => <LawmanPanel {...p} />,
  fixer: (p) => <FixerPanel {...p} />,
  medtech: (p) => <MedtechPanel {...p} />,
  netrunner: (p) => <NetrunnerPanel {...p} />,
};

export function RoleAbilityPanels({ detail, rules }: { detail: CharacterDetail; rules: CharacterRules }) {
  const ra = rules.roleAbilities;
  if (!ra || !detail.sheet.creation.finalized) return null;
  return (
    <>
      {detail.sheet.roles.map((r) => {
        const panel = PANELS[r.role.toLowerCase()];
        if (!panel) return null;
        const ability = rules.roles.find((x) => x.id.toLowerCase() === r.role.toLowerCase())?.ability;
        return (
          <SheetPanel key={r.role} title={`${ability ?? r.role} · Rank ${r.rank}`} icon={<Star size={16} />}>
            <div className={styles.stack}>{panel({ detail, rules: ra, rank: r.rank })}</div>
          </SheetPanel>
        );
      })}
    </>
  );
}

// Rockerboy: Charismatic Impact (CP:R p.144-145)

const SIZE_LABEL: Record<string, string> = { single: t('Uma pessoa (DV8)', 'Single person (DV8)'), small: t('Grupo de até 6 (DV10)', 'Group of up to 6 (DV10)'), huge: t('Multidão (DV12)', 'Huge group (DV12)') };

function RockerboyPanel({ detail, rules, rank }: PanelProps) {
  const rb = rules.rockerboy;
  const b = band(rb.bands, rank);
  const data = roleData<RockerboyData>(detail.sheet, 'rockerboy', { fans: [], locks: [] });
  const now = useGameClock().data?.seconds ?? 0;
  const { run, busy } = useRoleAction(detail);
  const [name, setName] = useState('');
  const [size, setSize] = useState('single');
  const [luck, setLuck] = useState<number | null>(0);
  const [favors, setFavors] = useState<Record<string, string>>({});
  return (
    <>
      {b && (
        <div className={styles.small}>
          <div><span className={styles.label}>{t('Onde toca', 'Venues')}</span> {tv(b.venue)}</div>
          <div><span className={styles.label}>{t('Uma pessoa', 'Single fan')}</span> {tv(b.single)}</div>
          <div><span className={styles.label}>{t('Grupo até 6', 'Small group')}</span> {tv(b.small)}</div>
          <div><span className={styles.label}>{t('Multidão', 'Huge group')}</span> {tv(b.huge)}</div>
        </div>
      )}
      {rb.note && <span className={styles.muted}>{tv(rb.note)}</span>}
      <div className={styles.card}>
        <span className={styles.label}>{t('Conquistar fãs (Rank + 1d10)', 'Win fans (Rank + 1d10)')}</span>
        <div className={styles.row}>
          <input className={styles.input} value={name} onChange={(e) => setName(e.target.value)} placeholder={t('Quem (o bartender, a festa...)', 'Who (the bartender, the party...)')} />
          <Select aria-label={t('Tamanho', 'Size')} value={size} onChange={(e) => setSize(e.target.value)}>
            {Object.entries(SIZE_LABEL).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
          </Select>
          <NumberInput aria-label="LUCK" className={styles.input} style={{ width: 52 }} min={0} max={10} value={luck} onChange={setLuck} title="LUCK" />
          <Button disabled={busy || !name.trim()} onClick={() => void run('role/rockerboy/fans', { name, size, luck: luck ?? 0 }).then((r) => r && setName(''))}>{t('Rolar', 'Roll')}</Button>
        </div>
      </div>
      {data.fans.length > 0 && (
        <ul className={styles.list}>
          {data.fans.map((f) => {
            const locked = data.locks.filter((l) => l.fanId === f.id && l.until > now);
            return (
              <li key={f.id} className={styles.card}>
                <div className={styles.between}><b>{f.name}</b><span className={styles.muted}>{SIZE_LABEL[f.size]}</span></div>
                <div className={styles.row}>
                  <input className={styles.input} value={favors[f.id] ?? ''} onChange={(e) => setFavors((o) => ({ ...o, [f.id]: e.target.value }))} placeholder={t('Favor pedido', 'Favor asked')} />
                  <Button disabled={busy || !(favors[f.id] ?? '').trim()} onClick={() => void run('role/rockerboy/favor', { fanId: f.id, favor: favors[f.id], luck: luck ?? 0 })}>{t('Pedir favor', 'Ask a favor')}</Button>
                  <Button variant="ghost" disabled={busy} onClick={() => void run('role/rockerboy/fans/remove', { id: f.id })}>{t('Remover', 'Remove')}</Button>
                </div>
                {locked.map((l) => <span key={l.favor} className={styles.muted}>{t('Bloqueado', 'Blocked')}: {l.favor} ({remainingLabel(l.until - now)})</span>)}
              </li>
            );
          })}
        </ul>
      )}
      <span className={styles.muted}>{rb.source}</span>
    </>
  );
}

// Media: Credibility (CP:R p.151-153)

function MediaPanel({ detail, rules, rank }: PanelProps) {
  const m = rules.media;
  const b = band(m.bands, rank);
  const data = roleData<MediaData>(detail.sheet, 'media', { rumors: [], stories: [], rumorChecks: [] });
  const viewer = useSheetViewer();
  const { run, busy } = useRoleAction(detail);
  const [tier, setTier] = useState(m.rumors[0]?.id ?? 'vague');
  const [text, setText] = useState('');
  const [story, setStory] = useState({ title: '', topic: '', easy: false, hard: 0, newInfo: false });
  return (
    <>
      {b && (
        <div className={styles.small}>
          <div><span className={styles.label}>{t('Fontes', 'Access')}</span> {tv(b.access)}</div>
          <div><span className={styles.label}>{t('Alcance', 'Audience')}</span> {tv(b.audience)}</div>
          <div><span className={styles.label}>{t('Credibilidade', 'Believability')}</span> {b.believability} {t('em 10', 'in 10')}</div>
          <div><span className={styles.label}>{t('Impacto', 'Impact')}</span> {tv(b.impact)}</div>
        </div>
      )}
      <table className={styles.table}>
        <thead><tr><th>{t('Boato', 'Rumor')}</th><th>{t('Passivo', 'Passive')}</th><th>{t('Ativo', 'Active')}</th></tr></thead>
        <tbody>{m.rumors.map((r) => <tr key={r.id} title={tv(r.text)}><td>{tv(r.label)}</td><td>DV{r.passive}</td><td>DV{r.active}</td></tr>)}</tbody>
      </table>
      <span className={styles.muted}>{t('Busca ativa: STAT + perícia (Library Search, Conversation, Interrogation) + 1d10 contra a coluna Ativo.', 'Active search: STAT + skill (Library Search, Conversation, Interrogation) + 1d10 against the Active column.')}</span>
      {!viewer.player && (
        <div className={styles.card}>
          <span className={styles.label}>{t('Mestre: boatos passivos (2× por semana, secreto)', 'GM: passive rumors (2× a week, secret)')}</span>
          <div className={styles.row}>
            <Button disabled={busy} onClick={() => void run('role/media/rumor-check')}>{t('Rolar Credibility + 1d10', 'Roll Credibility + 1d10')}</Button>
            <span className={styles.muted}>{t(`${data.rumorChecks.length} rolagem(ns) registradas`, `${data.rumorChecks.length} check(s) recorded`)}</span>
          </div>
          <div className={styles.row}>
            <Select aria-label={t('Nível', 'Tier')} value={tier} onChange={(e) => setTier(e.target.value)}>
              {m.rumors.map((r) => <option key={r.id} value={r.id}>{tv(r.label)}</option>)}
            </Select>
            <input className={`${styles.input} ${styles.grow}`} value={text} onChange={(e) => setText(e.target.value)} placeholder={t('Texto do boato para o Media', 'Rumor text for the Media')} />
            <Button disabled={busy || !text.trim()} onClick={() => void run('role/media/rumors', { tier, text }).then((r) => r && setText(''))}>{t('Entregar', 'Give')}</Button>
          </div>
        </div>
      )}
      {data.rumors.length > 0 && (
        <ul className={styles.list}>
          {data.rumors.map((r) => (
            <li key={r.id} className={styles.between}>
              <span><Badge tone="cyan">{tv(m.rumors.find((x) => x.id === r.tier)?.label ?? r.tier)}</Badge> {r.text}</span>
              {!viewer.player && <Button variant="ghost" disabled={busy} onClick={() => void run('role/media/rumors/remove', { id: r.id })}>×</Button>}
            </li>
          ))}
        </ul>
      )}
      <div className={styles.card}>
        <span className={styles.label}>{t('Publicar matéria (1d10 ≤ credibilidade, sem LUCK)', 'Publish a story (1d10 ≤ believability, no LUCK)')}</span>
        <div className={styles.row}>
          <input className={styles.input} value={story.title} onChange={(e) => setStory({ ...story, title: e.target.value })} placeholder={t('Título', 'Title')} />
          <input className={styles.input} value={story.topic} onChange={(e) => setStory({ ...story, topic: e.target.value })} placeholder={t('Tema', 'Topic')} />
        </div>
        <div className={styles.row}>
          <Checkbox checked={story.easy} onChange={(easy) => setStory({ ...story, easy })} label={t(`Prova fácil de entender (+${m.evidence.easy})`, `Easy-to-grasp evidence (+${m.evidence.easy})`)} />
          <span className={styles.small}>{t('Provas concretas', 'Hard evidence')}</span>
          <NumberInput aria-label={t('Provas concretas', 'Hard evidence')} className={styles.input} style={{ width: 52 }} min={0} max={20} value={story.hard} onChange={(v) => setStory({ ...story, hard: v ?? 0 })} />
          <span className={styles.muted}>{t(`mais de ${m.evidence.manyOver}: +${m.evidence.many}`, `over ${m.evidence.manyOver}: +${m.evidence.many}`)}</span>
          <Checkbox checked={story.newInfo} onChange={(newInfo) => setStory({ ...story, newInfo })} label={t('Tema repetido com informação nova', 'Repeated topic with new information')} />
        </div>
        <Button disabled={busy || !story.title.trim() || !story.topic.trim()}
          onClick={() => void run('role/media/publish', { title: story.title, topic: story.topic, easyEvidence: story.easy, hardEvidence: story.hard, newInformation: story.newInfo })
            .then((r) => r && setStory({ title: '', topic: '', easy: false, hard: 0, newInfo: false }))}>{t('Publicar', 'Publish')}</Button>
      </div>
      {data.stories.length > 0 && (
        <ul className={styles.list}>
          {data.stories.map((s) => (
            <li key={s.id} className={styles.small}>
              <b>{s.title}</b> <span className={styles.muted}>({s.topic})</span> — d10 {s.roll} / {s.chance}: <span className={s.believed ? styles.ok : styles.bad}>{s.believed ? t('acreditaram', 'believed') : t('não colou', 'not believed')}</span>
            </li>
          ))}
        </ul>
      )}
      <span className={styles.muted}>{m.source}</span>
    </>
  );
}

// Exec: Teamwork (CP:R p.153-157) — the team itself lives on the Equipe tab

const HOUSING_LABEL: Record<string, string> = {
  'corporate-conapt': 'Corporate Conapt', 'beaverville-house': 'Beaverville House', 'beaverville-mcmansion': 'Beaverville McMansion', 'luxury-penthouse': 'Luxury Penthouse',
};

function ExecPanel({ detail, rules, rank }: PanelProps) {
  const e = rules.exec;
  const data = roleData<ExecData>(detail.sheet, 'exec', { suitGiven: false, team: [] });
  const { run, busy } = useRoleAction(detail);
  const housing = [...e.housing].reverse().find((h) => rank >= h.rank);
  const [option, setOption] = useState(housing?.options[0] ?? '');
  const plan = [...e.traumaTeam].reverse().find((x) => rank >= x.rank);
  const slots = Math.max(0, ...e.teamSlots.filter((s) => rank >= s.rank).map((s) => s.count));
  const current = detail.sheet.housing.housingId;
  return (
    <>
      <div className={styles.row}>
        <span className={styles.label}>{t('Terno corporativo', 'Corporate suit')}</span>
        {data.suitGiven ? <span className={styles.ok}>{t('entregue', 'given')}</span>
          : <Button disabled={busy || rank < e.suit.rank} onClick={() => void run('role/exec/suit', { id: '' }, t('Terno no inventário.', 'Suit in the inventory.'))}>{t('Receber o terno', 'Receive the suit')}</Button>}
        <span className={styles.muted}>{e.suit.source}</span>
      </div>
      <div className={styles.row}>
        <span className={styles.label}>{t('Moradia corporativa', 'Corporate housing')}</span>
        {housing ? (
          <>
            {housing.options.length > 1 && (
              <Select aria-label={t('Moradia', 'Housing')} value={option} onChange={(ev) => setOption(ev.target.value)}>
                {housing.options.map((o) => <option key={o} value={o}>{HOUSING_LABEL[o] ?? o}</option>)}
              </Select>
            )}
            {current === option ? <span className={styles.ok}>{HOUSING_LABEL[option] ?? option} · {t('sem aluguel', 'rent free')}</span>
              : <Button disabled={busy} onClick={() => void run('role/exec/housing', { option }, t('Moradia atualizada.', 'Housing updated.'))}>{t(`Mudar para ${HOUSING_LABEL[option] ?? option}`, `Move to ${HOUSING_LABEL[option] ?? option}`)}</Button>}
          </>
        ) : <span className={styles.muted}>{t('a partir do Rank 2', 'from Rank 2')}</span>}
      </div>
      <div className={styles.row}>
        <span className={styles.label}>Trauma Team</span>
        <span className={plan ? styles.cyan : styles.muted}>{plan ? `${plan.plan} ${t('(paga pela empresa)', '(paid by the company)')}` : t('a partir do Rank 6', 'from Rank 6')}</span>
      </div>
      <div className={styles.row}>
        <span className={styles.label}>Team Members</span>
        <span>{data.team.length}/{slots}</span>
        <span className={styles.muted}>{t('Contratar e cuidar da Loyalty na aba Equipe.', 'Hire and manage Loyalty on the Team tab.')}</span>
      </div>
    </>
  );
}

// Lawman: Backup (CP:R p.158-159)

function LawmanPanel({ detail, rules, rank }: PanelProps) {
  const law = rules.lawman;
  const current = band(law.tiers, rank);
  const roll = useSheetRoll();
  const toast = useToast();
  const [busy, setBusy] = useState(false);
  return (
    <>
      {law.note && <span className={styles.small}>{tv(law.note)}</span>}
      <table className={styles.table}>
        <thead><tr><th>Rank</th><th>{t('Reforço', 'Backup')}</th><th>CN</th><th>SP</th><th>HP</th></tr></thead>
        <tbody>
          {law.tiers.map((tier) => (
            <tr key={tier.name} className={tier === current ? styles.current : undefined} title={tv(tier.text)}>
              <td>{tier.min === tier.max ? tier.min : `${tier.min}–${tier.max}`}</td><td>{tier.name} ×{tier.count}</td><td>{tier.combatNumber}</td><td>{tier.sp}</td><td>{tier.hp}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {roll?.backup ? (
        <Button variant="primary" disabled={busy} onClick={() => {
          setBusy(true);
          void roll.backup!().catch((e) => toast.notify(problemMessage(e), 'error')).finally(() => setBusy(false));
        }}>{t('Chamar reforço (Ação, no seu turno)', 'Call Backup (Action, on your Turn)')}</Button>
      ) : <span className={styles.muted}>{t(`Durante um combate da mesa: d10 ≤ ${rank} e o reforço chega sozinho na rodada sorteada.`, `During a table fight: d10 ≤ ${rank} and the Backup arrives on its own on the rolled Round.`)}</span>}
      <span className={styles.muted}>{law.source} · {detail.sheet.identity.handle ?? detail.sheet.identity.name}</span>
    </>
  );
}

// Fixer: Operator (CP:R p.159-161)

function FixerPanel({ detail, rules, rank }: PanelProps) {
  const f = rules.fixer;
  const b = band(f.bands, rank);
  const data = roleData<FixerData>(detail.sheet, 'fixer', { contacts: [], cultures: [], languages: [], lastNightMarketAt: null });
  const { run, busy } = useRoleAction(detail);
  const toast = useToast();
  const [contact, setContact] = useState({ name: '', who: '' });
  const [cultures, setCultures] = useState(data.cultures.join(', '));
  const [languages, setLanguages] = useState(data.languages.join(', '));
  const [midnight, setMidnight] = useState(false);
  const [organizing, setOrganizing] = useState(false);
  const split = (s: string) => s.split(',').map((x) => x.trim()).filter(Boolean);
  const organize = async () => {
    setOrganizing(true);
    try {
      const market = await characterApi.organizeMarket(detail.id, { version: detail.version, midnight });
      toast.notify(t(`Night Market criado: ${market.name}. O mestre o abre na mesa (aba Mercado).`, `Night Market created: ${market.name}. The GM opens it at the table (Market tab).`));
    } catch (e) {
      toast.notify(problemMessage(e), 'error');
    } finally {
      setOrganizing(false);
    }
  };
  return (
    <>
      {b && (
        <div className={styles.small}>
          <div><span className={styles.label}>{t('Contatos', 'Contacts')}</span> {tv(b.contacts)}</div>
          <div><span className={styles.label}>Reach</span> {tv(b.reachText)}</div>
          <div><span className={styles.label}>Haggle</span> {tv(b.haggle)}</div>
          <div><span className={styles.label}>Grease</span> {tv(b.grease)}</div>
        </div>
      )}
      <div className={styles.card}>
        <span className={styles.label}>{t('Rede de contatos', 'Contact web')}</span>
        <ul className={styles.list}>
          {data.contacts.map((c) => (
            <li key={c.id} className={styles.between}>
              <span><b>{c.name}</b>{c.who && <span className={styles.muted}> · {c.who}</span>}</span>
              <Button variant="ghost" disabled={busy} onClick={() => void run('role/fixer/contacts/remove', { id: c.id })}>×</Button>
            </li>
          ))}
        </ul>
        <div className={styles.row}>
          <input className={styles.input} value={contact.name} onChange={(e) => setContact({ ...contact, name: e.target.value })} placeholder={t('Nome', 'Name')} />
          <input className={styles.input} value={contact.who} onChange={(e) => setContact({ ...contact, who: e.target.value })} placeholder={t('Quem é', 'Who they are')} />
          <Button disabled={busy || !contact.name.trim()} onClick={() => void run('role/fixer/contacts', { id: null, name: contact.name, who: contact.who }).then((r) => r && setContact({ name: '', who: '' }))}>{t('Adicionar', 'Add')}</Button>
        </div>
      </div>
      {b && b.cultures > 0 && (
        <div className={styles.card}>
          <span className={styles.label}>Grease · {t(`até ${b.cultures} cultura(s) e ${b.languages} idioma(s) no nível 4`, `up to ${b.cultures} culture(s) and ${b.languages} language(s) at level 4`)}</span>
          <input className={styles.input} value={cultures} onChange={(e) => setCultures(e.target.value)} placeholder={t('Culturas, separadas por vírgula', 'Cultures, comma separated')} />
          <input className={styles.input} value={languages} onChange={(e) => setLanguages(e.target.value)} placeholder={t('Idiomas (Japanese, Spanish...)', 'Languages (Japanese, Spanish...)')} />
          <Button disabled={busy} onClick={() => void run('role/fixer/grease', { cultures: split(cultures), languages: split(languages) }, t('Grease salvo.', 'Grease saved.'))}>{t('Salvar', 'Save')}</Button>
        </div>
      )}
      {rank >= f.nightMarket.rank && (
        <div className={styles.row}>
          {rank >= f.nightMarket.midnightRank && <Checkbox checked={midnight} onChange={setMidnight} label="Midnight Market" />}
          <Button disabled={organizing} onClick={() => void organize()}>{t('Organizar um Night Market', 'Set up a Night Market')}</Button>
          <span className={styles.muted}>{t('Uma vez por mês da campanha', 'Once a campaign month')} ({f.nightMarket.source})</span>
        </div>
      )}
      <span className={styles.muted}>{f.source}</span>
    </>
  );
}

// Medtech: Medicine (CP:R p.149-150)

function MedtechPanel({ detail, rules, rank }: PanelProps) {
  const med = rules.medtech;
  const split = detail.sheet.roles.find((r) => r.role === 'Medtech')?.split ?? {};
  const pharmaPoints = split.pharmaceuticals ?? 0;
  const cryo = split.cryosystem ?? 0;
  const data = roleData<MedtechData>(detail.sheet, 'medtech', { known: [], doses: {} });
  const { run, busy } = useRoleAction(detail);
  const targets = useQuery({ queryKey: [...characterKeys.detail(detail.id), 'dose-targets'], queryFn: () => characterApi.doseTargets(detail.id) });
  const [target, setTarget] = useState<number | null>(null);
  const [batches, setBatches] = useState<number | null>(1);
  const skill = (id: string) => detail.report.skills.find((s) => s.skillId === id);
  const toggle = (id: string, on: boolean) => {
    const next = on ? [...data.known, id] : data.known.filter((k) => k !== id);
    void run('role/medtech/known', { drugs: next });
  };
  return (
    <>
      <div className={styles.row}>
        <span><span className={styles.label}>Surgery</span> {skill('surgery')?.level ?? 0} <span className={styles.muted}>(BASE {skill('surgery')?.base ?? 0})</span></span>
        <span><span className={styles.label}>Medical Tech</span> {skill('medical-tech')?.level ?? 0} <span className={styles.muted}>(BASE {skill('medical-tech')?.base ?? 0})</span></span>
        {Object.keys(split).length === 0 && <span className={styles.bad}>{t(`Distribua os ${rank} pontos de Medicine (botão "Distribuir" na Role).`, `Divide your ${rank} Medicine points ("Divide" next to the Role).`)}</span>}
      </div>
      <div className={styles.card}>
        <span className={styles.label}>{t(`Fármacos conhecidos (${data.known.length}/${pharmaPoints})`, `Known pharmaceuticals (${data.known.length}/${pharmaPoints})`)}</span>
        <div className={styles.row}>
          {med.pharmaceuticals.map((p) => (
            <Checkbox key={p.id} checked={data.known.includes(p.id)} disabled={busy || (!data.known.includes(p.id) && data.known.length >= pharmaPoints)}
              onChange={(on) => toggle(p.id, on)} label={p.name} />
          ))}
        </div>
      </div>
      {data.known.length > 0 && (
        <div className={styles.card}>
          <div className={styles.row}>
            <span className={styles.label}>{t('Doses', 'Doses')}</span>
            <span className={styles.small}>{t('Lotes', 'Batches')}</span>
            <NumberInput aria-label={t('Lotes', 'Batches')} className={styles.input} style={{ width: 52 }} min={1} max={10} value={batches} onChange={setBatches} />
            <span className={styles.muted}>{t(`${formatEb(med.synthesis.cost)} eb por lote · DV${med.synthesis.dv} · ${med.synthesis.hours}h`, `${formatEb(med.synthesis.cost)} eb per batch · DV${med.synthesis.dv} · ${med.synthesis.hours}h`)}</span>
          </div>
          <div className={styles.row}>
            <span className={styles.small}>{t('Aplicar em', 'Give to')}</span>
            <Select aria-label={t('Alvo', 'Target')} value={target ?? detail.id} onChange={(e) => setTarget(Number(e.target.value))}>
              {(targets.data ?? [{ id: detail.id, name: detail.sheet.identity.handle ?? detail.sheet.identity.name }]).map((x) => <option key={x.id} value={x.id}>{x.name}</option>)}
            </Select>
          </div>
          <ul className={styles.list}>
            {data.known.map((id) => {
              const p = med.pharmaceuticals.find((x) => x.id === id);
              if (!p) return null;
              const left = data.doses[id] ?? 0;
              return (
                <li key={id} className={styles.between} title={tv(p.effect)}>
                  <span><b>{p.name}</b> ×{left}<div className={styles.muted}>{tv(p.effect)}</div></span>
                  <span className={styles.row}>
                    <Button variant="ghost" disabled={busy} onClick={() => void run('role/medtech/synthesize', { drug: id, batches: batches ?? 1 })}>{t('Sintetizar', 'Synthesize')}</Button>
                    <Button disabled={busy || left <= 0} onClick={() => void run('role/medtech/dose', { drug: id, targetCharacterId: target ?? detail.id })}>{t('Aplicar', 'Apply')}</Button>
                  </span>
                </li>
              );
            })}
          </ul>
          {med.doseNote && <span className={styles.muted}>{tv(med.doseNote)}</span>}
        </div>
      )}
      {cryo > 0 && (
        <div className={styles.card}>
          <span className={styles.label}>Cryosystem Operation {cryo}</span>
          {med.cryosystem.filter((c) => c.level <= cryo).map((c) => <span key={c.level} className={styles.small}>{c.level}. {tv(c.benefit)}</span>)}
        </div>
      )}
      <span className={styles.muted}>{med.source} · {t('Um dia', 'A day')} = {DAY / 3600}h</span>
    </>
  );
}

// Netrunner: Interface (CP:R p.147, Netrunning p.195-218)

function NetrunnerPanel({ detail, rules, rank }: PanelProps) {
  const n = rules.netrunner;
  const actions = band(n.netActions, rank)?.actions ?? 2;
  const roll = useSheetRoll();
  const decks = detail.report.inventory.filter((i) => i.category === 'Netrunning');
  return (
    <>
      <div className={styles.row}><span className={styles.label}>{t('Ações de NET por turno', 'NET Actions per Turn')}</span> <b className={styles.cyan}>{actions}</b></div>
      <ul className={styles.list}>
        {n.abilities.map((a) => (
          <li key={a.id} className={styles.between}>
            <span><b>{a.name}</b> <span className={styles.muted}>{tv(a.text)}</span></span>
            {roll ? <Button variant="ghost" onClick={() => void roll.rollSkill(`Interface: ${a.name}`, rank)}>1d10+{rank}</Button>
              : <span className={styles.muted}>1d10+{rank}</span>}
          </li>
        ))}
      </ul>
      {decks.length > 0 && (
        <div className={styles.card}>
          <span className={styles.label}>{t('Deck, programas e hardware', 'Deck, programs and hardware')}</span>
          <span className={styles.small}>{decks.map((d) => (d.quantity > 1 ? `${tv(d.name)} ×${d.quantity}` : tv(d.name))).join(' · ')}</span>
        </div>
      )}
      <span className={styles.muted}>{n.source}</span>
    </>
  );
}
