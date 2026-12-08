import { useState } from 'react';
import { Crosshair, Dices, Download, HeartPulse, MapPin, RefreshCw, RotateCcw, RotateCw, SkipForward, Upload } from 'lucide-react';
import { downloadCharacter } from '../../api/characters';
import type { AttackMode, WeaponView } from '../../api/encounterTypes';
import type { ArmorLocation, RollKind, TableVisibility, TokenView, PlayerCharacter, PlayerEncounter } from '../../api/tableTypes';
import { Badge, Button, Checkbox, IconButton, Segmented } from '../../components/ui/ui';
import { skillName, t, tv } from '../../i18n';
import { WOUND_LABEL, WOUND_TONE } from '../combat/combat';
import { WeaponExtras } from '../combat/WeaponExtras';
import { ArmorControl } from './ArmorControl';
import { MartialMoves } from './MartialMoves';
import { CyberwareActions } from './CyberwareActions';
import { PreRollDialog } from '../characters/PreRollDialog';
import { hpBar } from '../../lib/hpBar';
import { NumField } from './NumField';
import { damageFormula } from './tokens';
import { cannotFire, quickModes, strikeModes } from './aim';
import styles from './Table.module.css';
import { AwarenessBlock } from './AwarenessBlock';
import { InjuryIcons } from './InjuryIcons';

// reroll: 1 more LUCK reserved for a free reroll from the chat
type Roll = (formula: string, kind: RollKind, label: string, visibility: TableVisibility, luck: number, reroll?: boolean) => void;

const signed = (n: number) => (n >= 0 ? `+${n}` : `${n}`);

// Numbers, weapons and skills (each one click from a server roll) and token facing. In a fight the numbers
// come from the combat table, otherwise from the sheet.
export function CharacterPanel({ character, encounter, token, onRoll, onTurn, onArmor, onAim, onReload, onUnjam, onPickUp, onSwitch, onImport, onCyber, onCyberUse, onPlaceToken, busy }: {
  character: PlayerCharacter | null;
  encounter: PlayerEncounter | null;
  token: TokenView | undefined;
  onRoll: Roll;
  onTurn: (delta: number) => void;
  /** The player's own armor up or down (ablation, repair). */
  onArmor?: (location: ArmorLocation, delta: number) => void;
  /** In a fight: aim with this weapon, as the strip's weapon chips do (target, mode, aimed shot). */
  onAim?: (weapon: WeaponView, mode: AttackMode, modeId?: string | null) => void;
  /** Reloads a weapon by its key, or one of its extra magazines (an Action on the player's Turn in a fight). */
  onReload?: (weaponKey: string, magazine?: string) => void;
  /** Switches a mode that stays on the weapon (an Action on the player's Turn in a fight). */
  onSwitch?: (weaponKey: string, mode: string) => void;
  /** switches an implant on (Sandevistan, Berserk...) in the live fight; targets for Flashbulb and the like */
  onCyber?: (slug: string, targets?: string[]) => void;
  /** posts an implant in the chat (flashlight finger, Shoulder Cam...) */
  onCyberUse?: (slug: string) => void;
  /** Imports the player's own sheet: creates it on an empty seat, or updates the GM's copy (same uid). */
  onImport?: (file: File) => void;
  /** Clears a jammed weapon (an Action on the player's Turn). */
  onUnjam?: (weaponKey: string) => void;
  /** Picks a thrown weapon up (on the player's Turn). */
  onPickUp?: (weaponKey: string) => void;
  /** No token of this seat on the scene: put one in the middle of the view. */
  onPlaceToken?: () => void;
  busy?: boolean;
}) {
  const [visibility, setVisibility] = useState<TableVisibility>('Public');
  const [luck, setLuck] = useState(0);
  const luckLeft = character?.luckAvailable ?? 0;
  const spend = Math.min(luck, luckLeft);
  const [reserve, setReserve] = useState(false);
  const canReserve = luckLeft >= spend + 1;
  // LUCK goes on Checks only (CP:R p.130) and is spent by the roll; Damage and Death Saves take none.
  const check = (formula: string, label: string) => { onRoll(formula, 'Check', label, visibility, spend, reserve && canReserve); setLuck(0); setReserve(false); };
  // skills with situational implant bonuses go through the pre-roll step (tick + LUCK); the rest roll at once
  const [preroll, setPreroll] = useState<{ name: string; total: number; situational: { label: string; value: number }[] } | null>(null);
  const [filter, setFilter] = useState('');
  const fighter = encounter?.queue.find((f) => f.own);
  if (!character && !fighter) return (
    <div className={styles.stack}>
      <span className={styles.muted}>{t('O mestre não ligou um personagem a este convite.', 'The GM didn\'t link a character to this invite.')}</span>
      {onImport && (
        <>
          <span className={styles.muted}>{t('Tem sua ficha no seu PC? Exporte-a na tela Personagens do seu aplicativo e importe aqui.', 'Have your sheet on your PC? Export it on the Characters page of your copy of the app and import it here.')}</span>
          <label className={styles.importButton}>
            <Upload size={15} /> {t('Importar minha ficha (.json)', 'Import my sheet (.json)')}
            <input type="file" accept="application/json,.json" hidden disabled={busy}
              onChange={(e) => { const f = e.target.files?.[0]; if (f) onImport(f); e.target.value = ''; }} />
          </label>
        </>
      )}
    </div>
  );

  const hp = fighter?.hp ?? character?.hp ?? 0;
  // In a fight the combat table's numbers; otherwise the sheet's.
  const armor = fighter?.spBody != null
    ? { spHead: fighter.spHead ?? null, maxSpHead: fighter.maxSpHead ?? null, spBody: fighter.spBody, maxSpBody: fighter.maxSpBody ?? null }
    : character ? character.armor : null;
  const weapons = fighter?.weapons ?? character?.weapons ?? [];
  const maxHp = fighter?.maxHp ?? character?.maxHp ?? 0;
  const skills = (character?.skills ?? [])
    .filter((s) => !filter || skillName(s.name, s.namePt).toLowerCase().includes(filter.toLowerCase()))
    .sort((a, b) => skillName(a.name, a.namePt).localeCompare(skillName(b.name, b.namePt)));

  return (
    <div className={styles.stack}>
      <div className={styles.rowBetween}>
        <span className={styles.heroName}>{character?.handle ?? character?.name ?? fighter?.name}</span>
        {fighter && <Badge tone={WOUND_TONE[fighter.woundState]}>{fighter.dead ? t('Morto', 'Dead') : WOUND_LABEL[fighter.woundState]}</Badge>}
      </div>
      <div className={styles.stack} style={{ gap: 4 }}>
        <span className={styles.rowBetween}>
          <span className={styles.label}>HP</span>
          <span><span className={styles.statBig}>{hp}</span><span className={styles.stat}> / {maxHp}</span></span>
        </span>
        <div className={styles.meter}>
          <div className={styles.meterFill} style={{ width: `${hpBar(hp, maxHp, fighter?.shieldHp, fighter?.shieldHpMax).hpPct}%` }} />
          {(fighter?.shieldHp ?? 0) > 0 && (
            <div className={styles.meterShield} title={t(`Escudo: ${fighter!.shieldHp} HP`, `Shield: ${fighter!.shieldHp} HP`)}
              style={{ left: `${hpBar(hp, maxHp, fighter?.shieldHp, fighter?.shieldHpMax).hpPct}%`, width: `${hpBar(hp, maxHp, fighter?.shieldHp, fighter?.shieldHpMax).shieldPct}%` }} />
          )}
        </div>
      </div>
      {character && <AwarenessBlock characterId={character.id} roundFlags={fighter?.roundFlags} />}
      <div className={styles.row}>
        {character && <span><span className={styles.label}>{t('Sorte', 'Luck')} </span><span className={styles.stat}>{character.luckAvailable}/{character.luck}</span></span>}
      </div>
      <div className={styles.row}>
        {armor && <ArmorControl armor={armor} busy={busy} onAdjust={character ? onArmor : undefined} />}
      </div>
      {fighter && (fighter.conditions.length > 0 || fighter.injuries.length > 0) && (
        <div className={styles.row}>
          {fighter.conditions.map((c) => <Badge key={c} tone="amber">{c.split(':')[0]}</Badge>)}
          <InjuryIcons injuries={fighter.injuries} />
        </div>
      )}

      {character && (
        <div className={styles.row}>
          <span className={styles.label}>{t('Sorte no próximo teste', 'LUCK on the next Check')}</span>
          <NumField label={t('Pontos de Sorte a gastar', 'LUCK points to spend')} min={0} max={luckLeft} value={spend} onChange={(n) => setLuck(Math.round(n))} />
          <span className={styles.muted}>{t('+1 por ponto (CP:R p.130)', '+1 a point (CP:R p.130)')}</span>
          <Checkbox checked={reserve && canReserve} disabled={!canReserve} onChange={setReserve} label={t('Reservar 1 Sorte para rerrolar', 'Reserve 1 LUCK to reroll')} />
        </div>
      )}
      <Segmented size="sm" ariaLabel={t('Quem vê as rolagens', 'Who sees the rolls')} value={visibility} onChange={setVisibility}
        options={[{ value: 'Public', label: t('Pública', 'Public') }, { value: 'Private', label: t('Privada', 'Private') }, { value: 'Secret', label: t('Secreta', 'Secret') }]} />

      {fighter?.mustDeathSave && (
        <Button variant="danger" icon={<HeartPulse size={15} />}
          onClick={() => onRoll('1d10', 'Plain', t(`Death Save (precisa de menos que ${fighter.deathSaveTarget})`, `Death Save (needs under ${fighter.deathSaveTarget})`), visibility, 0)}>
          {t('Rolar Death Save', 'Roll Death Save')}
        </Button>
      )}

      {!token && onPlaceToken && (
        <Button variant="primary" icon={<MapPin size={15} />} onClick={onPlaceToken}
          title={t('Põe seu token no meio do mapa; depois é só arrastar', 'Puts your token in the middle of the map; then just drag it')}>
          {t('Pôr meu token na cena', 'Put my token on the scene')}
        </Button>
      )}
      {token && (
        <div className={styles.row}>
          <span className={styles.label}>{t('Token', 'Token')}</span>
          <IconButton label={t('Girar −45°', 'Turn −45°')} onClick={() => onTurn(-45)}><RotateCcw size={14} /></IconButton>
          <IconButton label={t('Girar +45°', 'Turn +45°')} onClick={() => onTurn(45)}><RotateCw size={14} /></IconButton>
        </div>
      )}

      {weapons.length > 0 && (
        <div className={styles.section}>
          <span className={styles.label}>{t('Armas', 'Weapons')}</span>
          {weapons.map((w) => {
            const damage = damageFormula(w.damage ?? '');
            // In a fight the buttons aim through the map like the strip's chips; out of one, they roll in the chat.
            const fightWeapon = fighter && onAim ? fighter.weapons?.find((x) => x.key === w.key) ?? null : null;
            const blocked = fightWeapon ? (encounter?.activeId === fighter!.id ? cannotFire(fightWeapon) : t('Aguarde seu turno para atacar.', 'Wait for your Turn to attack.')) : null;
            return (
              <div key={w.key} className={styles.weapon}>
                <div className={styles.rowBetween}>
                  <strong>{w.name}{fightWeapon?.quality && fightWeapon.quality !== 'Standard' && <> <Badge tone={fightWeapon.quality === 'Excellent' ? 'cyan' : 'amber'}>{fightWeapon.quality}</Badge></>}{fightWeapon?.jammed && <> <Badge tone="red">{t('travada', 'jammed')}</Badge></>}</strong>
                  {w.magazine != null && <span className={styles.stat}>{w.rounds ?? 0}/{w.magazine}</span>}
                </div>
                <div className={styles.row}>
                  <Button icon={<Crosshair size={14} />} disabled={!!blocked} title={blocked ?? undefined}
                    onClick={() => (fightWeapon ? onAim!(fightWeapon, quickModes(fightWeapon)[0] ?? 'Single') : check(`1d10${signed(w.attackTotal)}`, t(`Ataque: ${w.name}`, `Attack: ${w.name}`)))}>
                    {t('Ataque', 'Attack')} {signed(w.attackTotal)}
                  </Button>
                  {fightWeapon && strikeModes(fightWeapon).map((m) => (
                    <Button key={m.modeId} variant="ghost" disabled={!!blocked}
                      title={blocked ?? [t('Golpe especial: escolha o alvo no mapa ou num cartão', 'Special Move: pick the target on the map or on a card'), ...(m.traits?.notes ?? [])].join('\n')}
                      onClick={() => onAim!(fightWeapon, 'Single', m.modeId)}>
                      ⚔ {tv(m.modeLabel ?? '')} {signed(m.attackTotal)}
                    </Button>
                  ))}
                  {w.autofireTotal != null && (
                    <Button variant="ghost" disabled={!!blocked} title={blocked ?? undefined}
                      onClick={() => (fightWeapon ? onAim!(fightWeapon, 'Autofire') : check(`1d10${signed(w.autofireTotal!)}`, t(`Autofire: ${w.name}`, `Autofire: ${w.name}`)))}>
                      Autofire {signed(w.autofireTotal)}
                    </Button>
                  )}
                  {onPickUp && fightWeapon?.thrown && (
                    <Button variant="ghost" disabled={busy || encounter?.activeId !== fighter!.id}
                      title={t('Arremessada: pegar do chão (o mestre diz onde caiu).', 'Thrown: pick it up (the GM says where it landed).')}
                      onClick={() => onPickUp(w.key)}>
                      {t('Pegar do chão', 'Pick up')}
                    </Button>
                  )}
                  {onUnjam && fightWeapon?.jammed && !fightWeapon.destroyed && (
                    <Button variant="danger" disabled={busy || encounter?.activeId !== fighter!.id}
                      title={fightWeapon.bolt ? t('Ferrolho: uma Ação para preparar o próximo tiro.', 'Bolt action: an Action to chamber the next round.')
                        : t('Travada (Poor Quality): destravar gasta uma Ação (CP:R p.344).', 'Jammed (Poor Quality): unjamming takes an Action (CP:R p.344).')}
                      onClick={() => onUnjam(w.key)}>
                      {fightWeapon.bolt ? t('Ferrolho', 'Work bolt') : t('Destravar', 'Unjam')}
                    </Button>
                  )}
                  {fightWeapon && (
                    <WeaponExtras weapon={fightWeapon} chipClass={styles.weaponChip}
                      blocked={busy ? t('Aguarde…', 'Wait…') : encounter?.activeId !== fighter!.id ? t('Aguarde seu turno: é uma Ação.', 'Wait for your Turn: it takes an Action.') : null}
                      onSwitch={onSwitch ? (mode) => onSwitch(w.key, mode) : undefined}
                      onReload={onReload ? (magazine) => onReload(w.key, magazine) : undefined} />
                  )}
                  {onReload && w.magazine != null && !w.noReload && (
                    <Button variant="ghost" icon={<RefreshCw size={14} />}
                      disabled={busy || (w.rounds ?? 0) >= w.magazine || (fightWeapon != null && encounter?.activeId !== fighter!.id)}
                      title={(w.rounds ?? 0) >= w.magazine ? t('Pente cheio.', 'Full magazine.') : fightWeapon && encounter?.activeId !== fighter!.id
                        ? t('Aguarde seu turno: recarregar é uma Ação.', 'Wait for your Turn: reloading is an Action.') : t('Recarregar com a munição do inventário', 'Reload from the inventory ammo')}
                      onClick={() => onReload(w.key)}>
                      {t('Recarregar', 'Reload')}
                    </Button>
                  )}
                  {damage && (
                    <Button variant="ghost" icon={<Dices size={14} />} onClick={() => onRoll(damage, 'Damage', t(`Dano: ${w.name}`, `Damage: ${w.name}`), visibility, 0)}>
                      {t('Dano', 'Damage')} {w.damage}
                    </Button>
                  )}
                </div>
              </div>
            );
          })}
          {!fighter && <span className={styles.muted}>{t('Fora de combate as rolagens vão para o chat; em combate, os botões miram pelo mapa.', 'Out of a fight the rolls go to the chat; in one, the buttons aim through the map.')}</span>}
        </div>
      )}

      {fighter && (
        <CyberwareActions traits={fighter.traits} active={fighter.activeCyber} onActivate={onCyber}
          implants={fighter.implants} immuneTo={fighter.hazards} onUse={onCyberUse}
          targets={encounter?.queue.filter((f) => f.id !== fighter.id && !f.masked && !f.dead).map((f) => ({ id: f.id, name: f.name }))}
          blocked={busy ? t('Aguarde…', 'Wait…') : encounter?.activeId !== fighter.id ? t('Aguarde seu turno: ativar é uma Ação.', 'Wait for your Turn: switching on is an Action.') : null} />
      )}

      {character && (
        <MartialMoves inFight={!!fighter} onRoll={check}
          forms={character.skills.filter((s) => s.skillId === 'martial-arts' && s.specialization).map((s) => ({ form: s.specialization!, total: s.total }))} />
      )}

      {character && character.skills.length > 0 && (
        <div className={styles.section}>
          <div className={styles.rowBetween}>
            <span className={styles.label}>{t('Perícias (1d10 + total)', 'Skills (1d10 + total)')}</span>
          </div>
          <input aria-label={t('Filtrar perícias', 'Filter skills')} value={filter} placeholder={t('Filtrar…', 'Filter…')} onChange={(e) => setFilter(e.target.value)} />
          <div className={styles.skillList}>
            {skills.map((s) => {
              const name = skillName(s.name, s.namePt) + (s.specialization ? ` (${s.specialization})` : '');
              return (
                <button key={s.key} type="button" className={styles.skillButton} onClick={() => (s.situationalParts?.length ? setPreroll({ name, total: s.total, situational: s.situationalParts }) : check(`1d10${signed(s.total)}`, name))}>
                  <span>{name}</span>
                  <span className={styles.skillTotal}>{signed(s.total)}</span>
                </button>
              );
            })}
          </div>
        </div>
      )}
      {preroll && (
        <PreRollDialog title={t(`Rolar ${preroll.name}`, `Roll ${preroll.name}`)} total={preroll.total} situational={preroll.situational}
          luckAvailable={luckLeft} onClose={() => setPreroll(null)}
          onRoll={(c) => { onRoll(`1d10${signed(preroll.total + c.bonus)}`, 'Check', [preroll.name, ...c.labels].join(' · '), visibility, c.luck, c.reroll); setPreroll(null); setLuck(0); setReserve(false); }} />
      )}
      {character && (
        <Button variant="ghost" icon={<Download size={13} />} onClick={() => downloadCharacter(character.id)}
          title={t('Baixa a ficha que o mestre hospeda (.cyberpunk.json), para guardar ou importar no seu aplicativo.', 'Downloads the sheet the GM hosts (.cyberpunk.json), to keep or import in your app.')}>
          {t('Baixar minha ficha (.json)', 'Download my sheet (.json)')}
        </Button>
      )}
      {character && onImport && (
        // same uid as the GM's copy: the server overwrites it instead of creating another
        <label className={styles.muted} style={{ display: 'inline-flex', alignItems: 'center', gap: 6, alignSelf: 'flex-start', cursor: busy ? 'default' : 'pointer' }}
          title={t('Substitui a ficha do mestre pela do arquivo exportado do seu aplicativo.', 'Replaces the GM\'s copy with the file exported from your app.')}>
          <Upload size={13} /> {t('Atualizar minha ficha (.json)', 'Update my sheet (.json)')}
          <input type="file" accept="application/json,.json" hidden disabled={busy}
            onChange={(e) => { const f = e.target.files?.[0]; if (f) onImport(f); e.target.value = ''; }} />
        </label>
      )}
    </div>
  );
}

/** The Initiative order of the fight on screen, with the fighter whose turn it is on top of the attention. */
export function InitiativePanel({ encounter, onEndTurn, busy }: { encounter: PlayerEncounter | null; onEndTurn?: () => void; busy?: boolean }) {
  if (!encounter) return <span className={styles.muted}>{t('Nenhum combate na cena agora.', 'No fight on the scene right now.')}</span>;
  const active = encounter.queue.find((f) => f.id === encounter.activeId);
  return (
    <div className={styles.stack}>
      <div className={styles.rowBetween}>
        <span className={styles.title}>{encounter.name}</span>
        <Badge tone="red">{t(`Rodada ${encounter.round}`, `Round ${encounter.round}`)}</Badge>
      </div>
      {active?.own && (
        <div className={styles.row}>
          <Badge tone="amber">{t('Sua vez! 1 movimento + 1 ação (CP:R p.168)', 'Your turn! 1 move + 1 action (CP:R p.168)')}</Badge>
          {onEndTurn && <Button icon={<SkipForward size={14} />} disabled={busy} onClick={onEndTurn}>{t('Passar o turno', 'End turn')}</Button>}
        </div>
      )}
      <div className={styles.queue}>
        {encounter.queue.map((f) => (
          <div key={f.id} className={`${styles.queueRow} ${f.side === 'Ally' ? styles.queueAlly : styles.queueEnemy} ${f.id === encounter.activeId ? styles.queueActive : ''}`}>
            <span className={styles.queueInit}>{f.initiative ?? '–'}</span>
            <span className={`${styles.queueName} ${f.masked ? styles.muted : ''}`}>{f.name}{f.own ? ` · ${t('você', 'you')}` : ''}</span>
            {!f.masked && <Badge tone={WOUND_TONE[f.woundState]}>{f.dead ? t('Morto', 'Dead') : WOUND_LABEL[f.woundState]}</Badge>}
          </div>
        ))}
      </div>
    </div>
  );
}
