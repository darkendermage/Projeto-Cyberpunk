import { Fragment, useState } from 'react';
import {
  Activity, Bandage, BedDouble, Crosshair, Dices, HeartPulse, Hospital, RotateCcw, Shield, ShieldMinus, Skull, Swords, Wrench, X,
} from 'lucide-react';
import type { CharacterDetail, CharacterRules, InjuryLocation, InjuryStatus } from '../../api/characterTypes';
import { Button, IconButton, Modal, NumberInput, Select, Switch } from '../../components/ui/ui';
import { INJURY_STATUS_LABEL, signed, WOUND_LABEL, QUALITY_LABEL } from './characterLabels';
import { SheetPanel, StateTag } from './CharacterUi';
import { healing } from './healing';
import { hospitalOptions } from './hospital';
import { hpBar } from '../../lib/hpBar';
import styles from './Characters.module.css';
import { t, tv } from '../../i18n';

export type Run = (path: string, body?: Record<string, unknown>, success?: string) => Promise<CharacterDetail | null>;

interface Props { detail: CharacterDetail; rules: CharacterRules; run: Run; busy: boolean; locked: boolean }

const woundTone = (w: string) => (w === 'Mortally' ? 'bad' : w === 'Seriously' ? 'warn' : 'ok') as 'ok' | 'warn' | 'bad';

/** HP, wound state, Death Save and the quick combat actions. Nothing here changes without an explicit action. */
export function HealthPanel({ detail, run, busy, locked }: Props) {
  const h = detail.report.health;
  const [damage, setDamage] = useState<number | null>(null);
  const [heal, setHeal] = useState<number | null>(null);
  const [location, setLocation] = useState<InjuryLocation>('Body');
  const [bypass, setBypass] = useState(false);
  const [melee, setMelee] = useState(false);
  const [roll, setRoll] = useState('');
  const [dialog, setDialog] = useState<'damage' | 'heal' | null>(null);
  const care = healing(h, detail.sheet.combat.stabilized);
  const healBy = async (amount: number, description?: string) => { if (await run('combat/heal', { amount, description })) { setHeal(null); setDialog(null); } };
  // a held shield shows after the HP, on the same scale (CP:R p.184)
  // Bulletproof Shield in hand or a Popup Shield (the report picks it)
  const shield = h.shieldHp ? { shieldHp: h.shieldHp, shieldHpMax: h.shieldHpMax ?? h.shieldHp, name: h.shieldName ?? '' } : undefined;
  const bar = hpBar(h.currentHp, h.maxHp, shield?.shieldHp, shield?.shieldHpMax);
  const scale = h.maxHp + (shield ? shield.shieldHpMax ?? 0 : 0);
  const mark = (h.seriouslyWoundedThreshold / Math.max(1, scale)) * 100;
  const conditions = detail.sheet.combat.conditions;

  return (
    <SheetPanel title={t('Pontos de vida', 'Hit Points')} icon={<HeartPulse size={16} />}>
      <div className={styles.bigNumbers}>
        <strong>{h.currentHp}</strong><span className={styles.muted}>/ {h.maxHp}</span>
        {shield && <span className={styles.cyan} title={tv(shield.name)}>+{shield.shieldHp} {t('escudo', 'shield')}</span>}
        <span className={styles.grow} />
        <StateTag tone={woundTone(h.woundState)}>{WOUND_LABEL[h.woundState]}</StateTag>
      </div>
      <div className={styles.meter} role="meter" aria-valuemin={0} aria-valuemax={h.maxHp} aria-valuenow={h.currentHp} aria-label={t('Pontos de vida', 'Hit Points')}>
        <div className={styles.meterFill} style={{ width: `${bar.hpPct}%` }} />
        {bar.shieldPct > 0 && <div className={styles.meterShield} style={{ left: `${bar.hpPct}%`, width: `${bar.shieldPct}%` }} title={t(`Escudo: ${shield?.shieldHp} HP`, `Shield: ${shield?.shieldHp} HP`)} />}
        <div className={styles.meterMark} style={{ left: `${mark}%` }} title={t(`Seriously Wounded abaixo de ${h.seriouslyWoundedThreshold}`, `Seriously Wounded below ${h.seriouslyWoundedThreshold}`)} />
      </div>
      <dl className={styles.kv}>
        <dt>{t('Seriously Wounded abaixo de', 'Seriously Wounded below')}</dt><dd>{h.seriouslyWoundedThreshold}</dd>
        <dt>{t('Penalidade do ferimento', 'Wound penalty')}</dt><dd>{h.woundActionPenalty ? signed(h.woundActionPenalty) : '—'}{h.woundMovePenalty ? ` · MOVE ${h.woundMovePenalty}` : ''}</dd>
        <dt>{t('Death Save (abaixo de)', 'Death Save (below)')}</dt><dd title={h.bodySource ? t(`BODY de ${h.bodySource}`, `BODY from ${h.bodySource}`) : 'BODY'}>{h.deathSave}</dd>
        <dt>{t('Penalidade de Death Save', 'Death Save penalty')}</dt><dd>{h.deathSavePenalty}{h.baseDeathSavePenalty ? ` (base ${h.baseDeathSavePenalty})` : ''}</dd>
        {h.stabilizationDv && <><dt>{t('Estabilizar', 'Stabilize')}</dt><dd>DV{h.stabilizationDv}</dd></>}
      </dl>
      {conditions.length > 0 && (
        <div className={styles.row}>
          {conditions.map((c) => <StateTag key={c} tone={c === 'Morto' ? 'bad' : 'warn'}>{c}</StateTag>)}
          <IconButton label={t('Limpar condições', 'Clear conditions')} disabled={busy || locked} onClick={() => run('combat/conditions/clear')}><X size={14} /></IconButton>
        </div>
      )}

      {locked ? <p className={`${styles.small} ${styles.muted}`}>{t('Conclua a criação para usar o painel de combate.', 'Finish creation to use the combat panel.')}</p> : (
        <>
          {/* Damage and healing open their own windows; stabilizing stays one click. */}
          <div className={styles.row}>
            <Button icon={<Swords size={14} />} disabled={busy} onClick={() => setDialog('damage')}>{t('Aplicar dano', 'Apply damage')}</Button>
            <Button icon={<Bandage size={14} />} disabled={busy} onClick={() => setDialog('heal')}>{t('Curar', 'Heal')}</Button>
            <Button variant="ghost" icon={<Activity size={14} />} disabled={busy || h.woundState === 'Unhurt'} onClick={() => run('combat/stabilize', {}, t('Estabilizado.', 'Stabilized.'))}>
              {t('Estabilizar', 'Stabilize')}
            </Button>
          </div>
          <Modal open={dialog === 'damage'} onClose={() => setDialog(null)} title={t('Aplicar dano', 'Apply damage')}>
            <div className={styles.panel} style={{ clipPath: 'none', border: 'none' }}>
              <p className={styles.small}>{t('Dano menos o SP do local; o que passar vai ao HP e abla a armadura (CP:R p.186).', "Damage minus the location's SP; what gets through goes to HP and ablates the armor (CP:R p.186).")}</p>
              <div className={styles.row}>
                <NumberInput className={`${styles.input} ${styles.inputSmall}`} min={0} max={999} allowEmpty value={damage} placeholder={t('dano', 'damage')} data-autofocus
                  aria-label={t('Dano a aplicar', 'Damage to apply')} onChange={setDamage} />
                <Select value={location} onChange={(e) => setLocation(e.target.value as InjuryLocation)} aria-label={t('Local', 'Location')}>
                  <option value="Body">{t('Corpo', 'Body')}</option>
                  <option value="Head">{t('Cabeça (Aimed Shot)', 'Head (Aimed Shot)')}</option>
                </Select>
                <Switch checked={bypass} onChange={setBypass} label={t('Ignora armadura', 'Ignores armor')} />
                <Switch checked={melee && !bypass} onChange={setMelee} label={t('Corpo a corpo (½ SP)', 'Melee (½ SP)')} />
              </div>
              <div className={styles.row}>
                <Button variant="primary" icon={<Swords size={14} />} disabled={busy || !(damage != null && damage > 0)}
                  onClick={async () => { if (await run('combat/damage', { amount: damage, location, bypassArmor: bypass, halveArmor: melee && !bypass })) { setDamage(null); setDialog(null); } }}>
                  {t('Aplicar dano', 'Apply damage')}
                </Button>
                <Button variant="ghost" onClick={() => setDialog(null)}>{t('Cancelar', 'Cancel')}</Button>
              </div>
            </div>
          </Modal>
          <Modal open={dialog === 'heal'} onClose={() => setDialog(null)} title={t('Curar', 'Heal')}>
            <div className={styles.panel} style={{ clipPath: 'none', border: 'none' }}>
              <p className={styles.small}>{t(`HP: ${h.currentHp}/${h.maxHp}.`, `HP: ${h.currentHp}/${h.maxHp}.`)}</p>
              <div className={styles.row}>
                <NumberInput className={`${styles.input} ${styles.inputSmall}`} min={0} max={999} allowEmpty value={heal} placeholder={t('HP', 'HP')} data-autofocus
                  aria-label={t('HP a recuperar', 'HP to recover')} onChange={setHeal} />
                <Button variant="primary" icon={<Bandage size={14} />} disabled={busy || !care.canHeal || !(heal != null && heal > 0)} onClick={() => healBy(heal!)}>{t('Curar', 'Heal')}</Button>
                {care.quick.map((n) => (
                  <Button key={n} variant="ghost" disabled={busy} onClick={() => healBy(n)}>+{n}</Button>
                ))}
                <Button variant="ghost" disabled={busy || !care.canHeal} onClick={() => healBy(care.missing, t('Cura completa', 'Full heal'))}>
                  {t('Curar tudo', 'Heal all')}
                </Button>
              </div>
              <div className={styles.row}>
                <Button icon={<BedDouble size={14} />} disabled={busy || !care.canRest}
                  title={care.canRest
                    ? t('Estabilizado: cada dia inteiro de descanso recupera HP igual ao BODY (CP:R p.222)', 'Stabilized: each full day of rest heals HP equal to BODY (CP:R p.222)')
                    : t('Só depois de estabilizar e com HP faltando (CP:R p.222)', 'Only once stabilized and missing HP (CP:R p.222)')}
                  onClick={() => healBy(care.rest, t('Descanso de 1 dia (CP:R p.222)', '1 day of rest (CP:R p.222)'))}>
                  {t(`Descanso (1 dia): +${care.rest}`, `Rest (1 day): +${care.rest}`)}
                </Button>
              </div>
            </div>
          </Modal>
          {h.mustRollDeathSave && (
            <div className={styles.row}>
              <Skull size={16} className={styles.red} aria-hidden />
              <span className={styles.small}>{t('Death Save no início do turno: d10 + ', 'Death Save at the start of the turn: d10 + ')}{h.deathSavePenalty} {t('abaixo de ', 'below ')}{h.deathSave}.</span>
              <input className={`${styles.input} ${styles.inputSmall}`} type="number" min={1} max={10} value={roll} placeholder="d10"
                aria-label={t('Resultado do d10 (vazio para rolar)', 'd10 result (empty to roll)')} onChange={(e) => setRoll(e.target.value)} />
              <Button icon={<Dices size={14} />} disabled={busy} onClick={async () => {
                if (await run('combat/death-save', { roll: roll ? Number(roll) : null })) setRoll('');
              }}>{roll ? t('Registrar', 'Record') : t('Rolar', 'Roll')} Death Save</Button>
            </div>
          )}
        </>
      )}
    </SheetPanel>
  );
}

/** Armor by location with current SP, manual ablation and repair. */
export function ArmorPanel({ detail, run, busy, locked }: Props) {
  const a = detail.report.armor;
  const health = detail.report.health;
  // a Popup Shield isn't in the inventory: its row comes from the report (CP:R p.365)
  const popup = health.shieldInstanceId && !detail.report.inventory.some((i) => i.instanceId === health.shieldInstanceId)
    ? { instanceId: health.shieldInstanceId, name: health.shieldName ?? 'Popup Shield', shieldHp: health.shieldHp ?? 0, shieldHpMax: health.shieldHpMax ?? 10 }
    : null;
  const shields = [...detail.report.inventory.filter((i) => i.shieldHpMax != null), ...(popup ? [popup] : [])];
  const row = (label: string, slot: 'Head' | 'Body', loc = slot === 'Head' ? a.head : a.body) => (
    <tr key={slot}>
      <td>{label}</td>
      <td className={styles.small}>{tv(loc.name) ?? '—'}{loc.fromCyberware && <span className={styles.tag}>{t('implante', 'implant')}</span>}</td>
      <td className={styles.total} title={t('SP atual / original', 'Current / original SP')}>{loc.sp}{loc.maxSp != null && loc.sp !== loc.maxSp ? <span className={styles.muted}>/{loc.maxSp}</span> : ''}</td>
      <td>
        <span className={styles.row} style={{ flexWrap: 'nowrap' }}>
          <IconButton label={t(`Ablar 1 SP (${label})`, `Ablate 1 SP (${label})`)} disabled={busy || loc.sp === 0} onClick={() => run('armor/ablate', { location: slot, amount: 1 })}>
            <ShieldMinus size={14} />
          </IconButton>
          {loc.instanceId && loc.maxSp != null && loc.sp < loc.maxSp && (
            <IconButton label={t(`Reparar ${tv(loc.name)}`, `Repair ${tv(loc.name)}`)} disabled={busy} onClick={() => run('armor/repair', { instanceId: loc.instanceId, location: slot })}><Wrench size={14} /></IconButton>
          )}
        </span>
      </td>
    </tr>
  );
  return (
    <SheetPanel title={t('Armadura', 'Armor')} icon={<Shield size={16} />}>
      <table className={styles.table}>
        <thead><tr><th>{t('Local', 'Location')}</th><th>{t('Peça', 'Piece')}</th><th className={styles.num}>SP</th><th /></tr></thead>
        <tbody>
          {row(t('Cabeça', 'Head'), 'Head')}
          {row(t('Corpo', 'Body'), 'Body')}
          {shields.map((s) => (
            <tr key={s.instanceId}><td>{t('Escudo', 'Shield')}</td><td className={styles.small}>{tv(s.name)}</td><td className={styles.total}>{s.shieldHp}/{s.shieldHpMax} HP</td>
              <td>
                {!locked && (
                  <span className={styles.row} style={{ flexWrap: 'nowrap' }}>
                    <IconButton label={t('Escudo leva 1 de dano', 'Shield takes 1 damage')} disabled={busy || (s.shieldHp ?? 0) <= 0} onClick={() => run('shield', { amount: -1, instanceId: s.instanceId })}>−</IconButton>
                    <IconButton label={t('Consertar 1 HP do escudo', 'Repair 1 shield HP')} disabled={busy || (s.shieldHp ?? 0) >= (s.shieldHpMax ?? 0)} onClick={() => run('shield', { amount: 1, instanceId: s.instanceId })}>+</IconButton>
                  </span>
                )}
              </td></tr>
          ))}
        </tbody>
      </table>
      <p className={styles.small}>
        {t('Penalidade: ', 'Penalty: ')}{a.penalty.ref || a.penalty.dex || a.penalty.move
          ? <span className={styles.amber}>-{a.penalty.ref} {t('REF, -', 'REF, -')}{a.penalty.dex} DEX, -{a.penalty.move} MOVE ({a.penaltySource}{t('), aplicada uma vez', '), applied once')}</span>
          : t('nenhuma', 'none')}
      </p>
    </SheetPanel>
  );
}

/** Equipped and carried weapons: Skill Base, ammunition, fire modes and reload. */
export function WeaponsPanel({ detail, run, busy, locked }: Props) {
  const weapons = detail.report.weapons;
  // a popup weapon implant with nothing inside does nothing yet: say where to fix it
  const emptyPopups = detail.report.cyberware.filter((c) => c.popupMelee != null && !c.hostedWeaponId);
  return (
    <SheetPanel title={t('Armas', 'Weapons')} icon={<Crosshair size={16} />}>
      {emptyPopups.map((p) => (
        <p key={p.instanceId} className={`${styles.small} ${styles.amber}`}>
          {t(`${tv(p.name)} sem arma dentro: escolha a arma na aba Cyberware (detalhes do implante).`, `${tv(p.name)} has no weapon inside: pick it on the Cyberware tab (implant details).`)}
        </p>
      ))}
      {weapons.length === 0 ? <p className={styles.muted}>{t('Nenhuma arma.', 'No weapons.')}</p> : (
        <table className={styles.table}>
          <thead><tr><th>{t('Arma', 'Weapon')}</th><th className={styles.num}>Base</th><th className={styles.num}>{t('Dano', 'Damage')}</th><th className={styles.num}>ROF</th><th className={styles.num}>{t('Munição', 'Ammo')}</th></tr></thead>
          <tbody>
            {weapons.map((w) => {
              const ranged = w.calibers.length > 0;
              return (
                <Fragment key={w.instanceId}>
                <tr className={w.equipped ? undefined : styles.dim}>
                  <td>
                    <div>
                      {tv(w.name)}{w.quality !== 'Standard' && <span className={styles.tag} title={QUALITY_LABEL[w.quality]}>{w.quality === 'Excellent' ? 'Excellent' : 'Poor'}</span>}
                      {w.destroyed && <span className={styles.tag}>{t('Destruída', 'Destroyed')}</span>}
                      {w.cyberware && <span className={`${styles.tag} ${styles.tagCyber}`} title={t('Implante que ataca: sempre à mão', 'An implant that attacks: always at hand')}>Cyberware</span>}
                      {w.hostedIn && <span className={`${styles.tag} ${styles.tagCyber}`} title={t('No braço: sempre à mão, sacar e guardar não gasta Ação (CP:R p.365)', 'In the arm: always at hand, drawing and stowing takes no Action (CP:R p.365)')}>{tv(w.hostedIn)}</span>}
                      {w.mountedOn && <span className={styles.tag} title={t('No suporte de arma pesada do veículo: um passageiro dispara (CP:R p.164)', "On the vehicle's heavy weapon mount: a passenger fires it (CP:R p.164)")}>{tv(w.mountedOn)}</span>}
                    </div>
                    <div className={styles.source}>
                      {w.skillName}{w.autofireMultiplier ? ` · Autofire ${w.autofireMultiplier} (base ${w.autofireTotal})` : ''}
                      {w.attachmentSlots > 0 ? t(` · anexos ${w.attachments.length}/${w.attachmentSlots}`, ` · attachments ${w.attachments.length}/${w.attachmentSlots}`) : ''}
                    </div>
                  </td>
                  <td className={styles.total} title={(w.attackBonuses ?? []).map((p) => `${tv(p.label)} +${p.value}`).join('\n') || undefined}>{w.attackTotal ?? w.skillTotal}</td>
                  <td className={styles.num}>{tv(w.damage)}</td>
                  <td className={styles.num}>{w.rof}</td>
                  <td className={styles.num} title={w.shots != null ? t('Conte os disparos à mão e recarregue entre combates', 'Count the shots by hand and reload between fights') : w.loadedAmmo ?? undefined}>
                    {ranged ? `${w.loadedRounds}/${w.magazine ?? '—'}` : w.shots != null ? t(`${w.shots} tiro(s)`, `${w.shots} shot(s)`) : '—'}
                  </td>
                </tr>
                {!locked && (
                  <tr>
                    <td colSpan={5}>
                      {ranged && <div className={styles.row}>
                        <Button disabled={busy || w.loadedRounds < 1} onClick={() => run('weapons/fire', { instanceId: w.instanceId, mode: 'Single' })}>{t('Disparar', 'Fire')}</Button>
                        {w.autofireMultiplier && (
                          <>
                            <Button disabled={busy || w.loadedRounds < 10} title={t('10 balas (CP:R p.173)', '10 rounds (CP:R p.173)')}
                              onClick={() => run('weapons/fire', { instanceId: w.instanceId, mode: 'Autofire' })}>Autofire</Button>
                            <Button disabled={busy || w.loadedRounds < 10} title={t('10 balas (CP:R p.174)', '10 rounds (CP:R p.174)')}
                              onClick={() => run('weapons/fire', { instanceId: w.instanceId, mode: 'Suppressive' })}>{t('Supressão', 'Suppression')}</Button>
                          </>
                        )}
                        {w.noReload
                          ? <span className={styles.source} title={t('Descartável: vem carregada e não pode ser recarregada.', "Disposable: comes loaded and can't be reloaded.")}>{t('Descartável', 'Disposable')}</span>
                          : <IconButton label={t(`Recarregar ${tv(w.name)}`, `Reload ${tv(w.name)}`)} disabled={busy || (w.magazine != null && w.loadedRounds >= w.magazine)}
                              onClick={() => run('weapons/reload', { instanceId: w.instanceId })}><RotateCcw size={14} /></IconButton>}
                        {w.loadedAmmo && <span className={styles.source}>{w.loadedAmmo}</span>}
                        {(w.extraMagazines ?? []).map((m) => (
                          <Button key={m.id} variant="ghost" icon={<RotateCcw size={14} />} disabled={busy || m.rounds >= m.capacity}
                            title={m.refill ? t('Recarregar a bateria (sem gastar item)', 'Recharge (no item spent)') : t('Recarregar com a munição do inventário', 'Reload from the inventory ammo')}
                            onClick={() => run('weapons/reload', { instanceId: w.instanceId, magazine: m.id })}>
                            {m.label} {m.rounds}/{m.capacity}
                          </Button>
                        ))}
                      </div>}
                      {(w.switchModes || w.destroyed) && <div className={styles.row}>
                        {w.switchModes && (
                          <Select aria-label={t(`Modo de ${tv(w.name)}`, `${tv(w.name)} mode`)} disabled={busy} value={w.mode ?? w.switchModes[0].id}
                            onChange={(e) => run('weapons/mode', { instanceId: w.instanceId, mode: e.target.value })}>
                            {w.switchModes.map((m) => <option key={m.id} value={m.id}>{m.label}</option>)}
                          </Select>
                        )}
                        {w.destroyed && (
                          <Button variant="ghost" disabled={busy} title={t('A arma foi refeita ou substituída', 'The weapon was rebuilt or replaced')}
                            onClick={() => run('weapons/repair', { instanceId: w.instanceId })}>{t('Marcar como consertada', 'Mark as repaired')}</Button>
                        )}
                      </div>}
                    </td>
                  </tr>
                )}
                </Fragment>
              );
            })}
          </tbody>
        </table>
      )}
    </SheetPanel>
  );
}

// Installed attachments plus the ones in the inventory that fit. The server checks class/slots/Exotic (CP:R p.95).
export function Attachments({ detail, weaponId, slots, run, busy }: { detail: CharacterDetail; weaponId: string; slots: number; run: Run; busy: boolean }) {
  const [pick, setPick] = useState('');
  const entry = detail.sheet.inventory.find((e) => e.instanceId === weaponId);
  const installed = entry?.weapon?.attachments ?? [];
  const taken = new Set(detail.sheet.inventory.flatMap((e) => e.weapon?.attachments ?? []));
  const lines = new Map(detail.report.inventory.map((i) => [i.instanceId, i]));
  const free = detail.report.inventory.filter((i) => i.category === 'WeaponAttachment' && (!taken.has(i.instanceId) || i.quantity > 1));
  if (installed.length === 0 && free.length === 0) return null;
  return (
    <div className={styles.row} style={{ marginTop: 4 }}>
      <span className={styles.source}>{t('Anexos', 'Attachments')}{slots > 0 ? ` (${slots} slots)` : ''}:</span>
      {installed.map((id) => (
        <span key={id} className={styles.tag} style={{ display: 'inline-flex', alignItems: 'center', gap: 4 }}>
          {tv(lines.get(id)?.name) ?? id}
          <IconButton label={t(`Retirar ${tv(lines.get(id)?.name)}`, `Take out ${tv(lines.get(id)?.name)}`)} disabled={busy}
            onClick={() => run('weapons/detach', { weaponInstanceId: weaponId, attachmentInstanceId: id })}><X size={12} /></IconButton>
        </span>
      ))}
      {free.length > 0 && (
        <>
          <Select value={pick} onChange={(e) => setPick(e.target.value)} aria-label={t('Acessório a instalar', 'Attachment to install')}>
            <option value="">{t('Instalar acessório…', 'Install attachment…')}</option>
            {free.map((i) => <option key={i.instanceId} value={i.instanceId}>{tv(i.name)}{i.quantity > 1 ? ` (x${i.quantity})` : ''}</option>)}
          </Select>
          <Button disabled={busy || !pick} onClick={async () => {
            if (await run('weapons/attach', { weaponInstanceId: weaponId, attachmentInstanceId: pick })) setPick('');
          }}>{t('Instalar', 'Install')}</Button>
        </>
      )}
    </div>
  );
}

/** Pick the tier to pay: everything at that DV or lower is treated in one visit (CP:R p.225). */
function TreatDialog({ options, balance, source, busy, onClose, onTreat }: {
  options: ReturnType<typeof hospitalOptions>; balance: number; source: string; busy: boolean;
  onClose: () => void; onTreat: (dv: number, paid: boolean) => void;
}) {
  // the cheapest tier that treats everything comes first
  const full = options.find((o) => o.left.length === 0) ?? options[options.length - 1];
  const [dv, setDv] = useState(full.dv);
  const [paid, setPaid] = useState(true);
  const chosen = options.find((o) => o.dv === dv) ?? full;
  return (
    <Modal open onClose={onClose} title={t('Tratar Critical Injuries', 'Treat Critical Injuries')}>
      <div className={styles.panel} style={{ clipPath: 'none', border: 'none' }}>
        <p className={styles.small}>{t(`No hospital você paga só a maior DV de Treatment da visita; tudo com DV igual ou menor sai tratado (${source}).`, `At the hospital you pay only the highest Treatment DV of the visit; everything at that DV or lower is treated (${source}).`)}</p>
        <ul className={styles.list}>
          {options.map((o) => (
            <li key={o.dv} className={styles.listItem} data-tone={o.dv === dv ? 'ok' : undefined}>
              <label className={styles.grow} style={{ cursor: 'pointer' }}>
                <input type="radio" name="hospital-tier" checked={o.dv === dv} onChange={() => setDv(o.dv)} />{' '}
                <strong>DV{o.dv}{o.dv >= 17 ? '+' : ''}</strong> · {o.price.toLocaleString()}eb
                <div className={styles.small}>{t('Trata: ', 'Treats: ')}{o.treats.map((n) => tv(n)).join(', ')}</div>
                {o.left.length > 0 && <div className={`${styles.small} ${styles.muted}`}>{t('Ficam: ', 'Left: ')}{o.left.map((n) => tv(n)).join(', ')}</div>}
              </label>
            </li>
          ))}
        </ul>
        <Switch checked={paid} onChange={setPaid} label={t('Pagar o hospital (desligado: um Medtech da equipe tratou, sem custo)', 'Pay the hospital (off: a crew Medtech treated it, free)')} />
        <div className={styles.row}>
          <Button variant="primary" icon={<Hospital size={14} />} disabled={busy || (paid && chosen.price > balance)}
            title={paid && chosen.price > balance ? t('Saldo insuficiente', 'Not enough money') : undefined}
            onClick={() => onTreat(chosen.dv, paid)}>
            {paid ? t(`Pagar ${chosen.price.toLocaleString()}eb e tratar`, `Pay ${chosen.price.toLocaleString()}eb and treat`) : t('Tratar', 'Treat')}
          </Button>
          <Button variant="ghost" onClick={onClose}>{t('Cancelar', 'Cancel')}</Button>
        </div>
      </div>
    </Modal>
  );
}

/** Critical Injuries from the official tables, with Quick Fix and Treatment as the rules describe them. */
export function InjuriesPanel({ detail, rules, run, busy, locked }: Props) {
  const [location, setLocation] = useState<InjuryLocation>('Body');
  const [name, setName] = useState('');
  const [bonus, setBonus] = useState(true);
  const [showHealed, setShowHealed] = useState(false);
  const [treating, setTreating] = useState(false);
  const table = rules.criticalInjuries.filter((i) => i.location === location);
  const options = hospitalOptions(detail, rules);
  const injuries = detail.sheet.injuries.filter((i) => showHealed || i.status !== 'Healed');
  const def = (n: string, l: InjuryLocation) => rules.criticalInjuries.find((i) => i.name === n && i.location === l);
  const setStatus = (id: string, status: InjuryStatus) => run(`injuries/${id}`, { status });

  return (
    <SheetPanel title="Critical Injuries" icon={<Skull size={16} />}
      actions={(
        <>
          {!locked && options.length > 0 && (
            <Button icon={<Hospital size={14} />} disabled={busy} onClick={() => setTreating(true)}
              title={t('Hospital: paga a maior DV e trata todas as lesões com DV igual ou menor (CP:R p.225)', 'Hospital: pay the highest DV and treat every injury at that DV or lower (CP:R p.225)')}>
              {t('Tratar lesões', 'Treat injuries')}
            </Button>
          )}
          <Switch checked={showHealed} onChange={setShowHealed} label={t('Histórico', 'History')} />
        </>
      )}>
      {treating && <TreatDialog options={options} balance={detail.sheet.wallet.balance} source={rules.hospital?.source ?? 'CP:R p.225'} busy={busy}
        onClose={() => setTreating(false)}
        onTreat={async (dv, paid) => { if (await run('injuries/treat', { dv, paid }, t('Lesões tratadas.', 'Injuries treated.'))) setTreating(false); }} />}
      {injuries.length === 0 ? <p className={`${styles.small} ${styles.muted}`}>{t('Nenhuma lesão ', 'No injury ')}{showHealed ? 'registrada' : t('ativa', 'active')}.</p> : (
        <ul className={styles.list}>
          {injuries.map((i) => {
            const d = def(i.name, i.location);
            return (
              <li key={i.id} className={styles.listItem} data-tone={i.status === 'Active' ? 'bad' : i.status === 'QuickFixed' ? 'warn' : 'ok'}>
                <div className={styles.grow}>
                  <div><strong>{tv(i.name)}</strong> <span className={styles.muted}>({i.location === 'Head' ? t('cabeça', 'head') : t('corpo', 'body')}{i.detail ? `, ${tv(i.detail)}` : ''})</span></div>
                  <div className={styles.small}>{tv(d?.effect)}{d?.deathSave && ' Base Death Save Penalty +1.'}</div>
                  <div className={styles.source}>
                    {INJURY_STATUS_LABEL[i.status]} · Quick Fix: {d?.quickFix ?? 'N/A'} · Treatment: {d?.treatment}
                  </div>
                </div>
                {!locked && i.status !== 'Healed' && (
                  <div className={styles.column} style={{ gap: 4 }}>
                    {i.status === 'Active' && d?.quickFix && <Button disabled={busy} onClick={() => setStatus(i.id, 'QuickFixed')}>Quick Fix</Button>}
                    {i.status === 'QuickFixed' && <Button disabled={busy} title={t('O efeito voltou (fim do dia ou lesão sofrida de novo)', 'The effect came back (end of day or injury suffered again)')} onClick={() => setStatus(i.id, 'Active')}>{t('Reativar', 'Reactivate')}</Button>}
                    <Button disabled={busy} onClick={() => setStatus(i.id, 'Healed')}>{t('Tratada', 'Treated')}</Button>
                    <IconButton label={t('Remover lançamento', 'Remove entry')} disabled={busy} onClick={() => run(`injuries/${i.id}/remove`)}><X size={14} /></IconButton>
                  </div>
                )}
              </li>
            );
          })}
        </ul>
      )}
      {!locked && (
        <div className={styles.row}>
          <Select value={location} onChange={(e) => { setLocation(e.target.value as InjuryLocation); setName(''); }} aria-label={t('Tabela', 'Table')}>
            <option value="Body">{t('Corpo', 'Body')}</option>
            <option value="Head">{t('Cabeça', 'Head')}</option>
          </Select>
          <Select value={name} onChange={(e) => setName(e.target.value)} aria-label={t('Lesão', 'Injury')}>
            <option value="">{t('Lesão (2d6)…', 'Injury (2d6)…')}</option>
            {table.map((i) => <option key={i.name} value={i.name}>{i.roll} · {tv(i.name)}</option>)}
          </Select>
          <Switch checked={bonus} onChange={setBonus} label={t('+5 dano bônus', '+5 bonus damage')} />
          <Button disabled={busy || !name} onClick={async () => {
            if (await run('injuries', { location, name, applyBonusDamage: bonus })) setName('');
          }}>{t('Registrar', 'Record')}</Button>
        </div>
      )}
    </SheetPanel>
  );
}
