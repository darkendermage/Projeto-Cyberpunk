import { useState } from 'react';
import type { ActiveCyberState, CyberTrait, ImplantView } from '../../api/encounterTypes';
import { Badge, Select } from '../../components/ui/ui';
import { t, tv } from '../../i18n';
import { hazardList as hazards } from './cyber';
import styles from './Table.module.css';

const KIND_LABEL: Record<string, (x: CyberTrait) => string> = {
  initiative: (x) => t(`+${x.add} Iniciativa`, `+${x.add} Initiative`),
  aimed: (x) => t(`+${x.add} tiro mirado`, `+${x.add} aimed shot`),
  rangedFar: (x) => t(`+${x.add} a ${x.value} m+`, `+${x.add} at ${x.value} m+`),
  dodgeAnyRef: () => t('esquiva tiros', 'dodges bullets'),
  ignoreSeriously: () => t('ignora Seriously Wounded', 'ignores Seriously Wounded'),
  noHeadDouble: () => t('cabeça sem dano dobrado', 'no double head damage'),
  immune: (x) => t(`imune: ${[...x.injuries, hazards(x.hazards)].filter(Boolean).join(', ')}`, `immune: ${[...x.injuries, hazards(x.hazards)].filter(Boolean).join(', ')}`),
  statMin: (x) => `${x.stats.join('/')} ≥ ${x.value}`,
  wieldBody: (x) => t(`empunha como BODY ${x.value}`, `wields as BODY ${x.value}`),
  shield: (x) => t(`escudo ${x.value} HP`, `shield ${x.value} HP`),
  hardened: () => t('blindado contra EMP', 'EMP hardened'),
  empCoating: (x) => t(`${x.count ?? 1} camada(s) anti-EMP`, `${x.count ?? 1} EMP layer(s)`),
  healing: (x) => t(`cura ${x.value}× BODY por dia`, `heals ${x.value}× BODY a day`),
  lowLight: () => t('enxerga no escuro e na fumaça', 'sees in darkness and smoke'),
};

// The fighter's implants at the table: what applies by itself (shown, already in the rolls), notes, what is switched
// on with a button (Sandevistan, Berserk, Flashbulb on a target, DeathTrance until switched off...) and every implant
// to use in the chat; the GM can knock one out (EMP) or bring it back.
export function CyberwareActions({ traits, active, blocked, onActivate, implants, immuneTo, coating, targets, onUse, onDisable }: {
  traits: CyberTrait[] | null | undefined;
  active?: Record<string, ActiveCyberState> | null;
  /** why the buttons are off right now (not your Turn...) */
  blocked?: string | null;
  onActivate?: (slug: string, targets?: string[]) => void;
  implants?: ImplantView[] | null;
  /** hazards the fighter is immune to right now (toggles included) */
  immuneTo?: string[] | null;
  /** FBC EMP Coating layers left */
  coating?: number;
  /** who an implant can hit (Flashbulb, Gang Jazzler...) */
  targets?: { id: string; name: string }[];
  onUse?: (slug: string) => void;
  /** GM only: off = knock out for a minute, false = back on */
  onDisable?: (slug: string, off: boolean) => void;
}) {
  const [aiming, setAiming] = useState<string | null>(null);
  const [target, setTarget] = useState('');
  const list = traits ?? [];
  const pieces = implants ?? [];
  if (list.length === 0 && pieces.length === 0) return null;
  const passive = list.filter((x) => x.kind && x.kind !== 'note');
  const notes = list.filter((x) => x.kind === 'note');
  const switches = list.filter((x) => x.activate);
  const knockedOut = pieces.filter((p) => p.disabledUntil != null);

  const press = (x: CyberTrait) => {
    if (x.activate?.effect === 'area' && !active?.[x.slug]) {
      setAiming(aiming === x.slug ? null : x.slug);
      setTarget(targets?.[0]?.id ?? '');
      return;
    }
    onActivate?.(x.slug);
  };

  return (
    <div className={styles.section}>
      <span className={styles.label}>Cyberware</span>
      {(immuneTo?.length || knockedOut.length > 0 || (coating ?? 0) > 0) ? (
        <span className={styles.row}>
          {!!immuneTo?.length && <Badge tone="cyan">🛡 {t(`Imune a ${hazards(immuneTo)}`, `Immune to ${hazards(immuneTo)}`)}</Badge>}
          {(coating ?? 0) > 0 && <Badge tone="cyan">{t(`EMP Coating: ${coating}`, `EMP Coating: ${coating}`)}</Badge>}
          {knockedOut.map((p) => <Badge key={p.slug} tone="red">⚠ {tv(p.name)} {t(`desligado até a rodada ${p.disabledUntil}`, `off until Round ${p.disabledUntil}`)}</Badge>)}
        </span>
      ) : null}
      {passive.length > 0 && (
        <span className={styles.row}>
          {passive.map((x) => (
            <span key={`${x.slug}-${x.kind}`} title={`${tv(x.note)} (${x.source})`}><Badge tone="cyan">{tv(x.label)}: {KIND_LABEL[x.kind!]?.(x) ?? x.kind}</Badge></span>
          ))}
        </span>
      )}
      {switches.length > 0 && (
        <span className={styles.row}>
          {switches.map((x) => {
            const on = active?.[x.slug];
            const toggle = !!x.activate?.toggle;
            if (on && !toggle)
              return <span key={x.slug} title={tv(x.note)}><Badge tone="amber">⚡ {tv(x.label)} {t(`ligado até a rodada ${on.untilRound}`, `on until Round ${on.untilRound}`)}</Badge></span>;
            return (
              <button key={x.slug} type="button" className={`${styles.weaponChip} ${on || aiming === x.slug ? styles.weaponChipOn : ''}`}
                disabled={!onActivate || !!blocked}
                title={[tv(x.note), x.source, x.activate?.cooldown ? t(`Recarga: ${Math.round(x.activate.cooldown / 60)} min do relógio da campanha`, `Cooldown: ${Math.round(x.activate.cooldown / 60)} min of campaign time`) : null, blocked].filter(Boolean).join('\n')}
                onClick={() => press(x)}>
                ⚡ {on ? t(`Desligar ${tv(x.label)}`, `Switch off ${tv(x.label)}`) : t(`Ativar ${tv(x.label)}`, `Switch on ${tv(x.label)}`)}
              </button>
            );
          })}
        </span>
      )}
      {aiming && (
        <span className={styles.row}>
          {targets && targets.length > 0 ? (
            <>
              <Select aria-label={t('Alvo', 'Target')} value={target} onChange={(e) => setTarget(e.target.value)}>
                {targets.map((x) => <option key={x.id} value={x.id}>{x.name}</option>)}
              </Select>
              <button type="button" className={styles.weaponChip} disabled={!target || !!blocked}
                onClick={() => { onActivate?.(aiming, [target]); setAiming(null); }}>
                {t('Usar no alvo', 'Use on target')}
              </button>
            </>
          ) : <span className={styles.muted}>{t('Nenhum alvo no combate.', 'No target in the fight.')}</span>}
        </span>
      )}
      {notes.length > 0 && (
        <span className={styles.row}>
          {notes.map((x) => <span key={`${x.slug}-note`} title={`${tv(x.note)} (${x.source})`}><Badge>{tv(x.label)}</Badge></span>)}
        </span>
      )}
      {pieces.length > 0 && (onUse || onDisable) && (
        <details>
          <summary className={styles.muted}>{t(`Implantes (${pieces.length})`, `Implants (${pieces.length})`)}</summary>
          <div className={styles.section}>
            {pieces.map((p) => (
              <span key={p.slug} className={styles.row} title={p.effect ? tv(p.effect) : undefined}>
                <span>{tv(p.name)}{p.hardened ? ' 🛡' : ''}</span>
                {onUse && (
                  <button type="button" className={styles.weaponChip} disabled={p.disabledUntil != null} onClick={() => onUse(p.slug)}>
                    🔧 {t('Usar', 'Use')}
                  </button>
                )}
                {onDisable && (
                  <button type="button" className={styles.weaponChip} onClick={() => onDisable(p.slug, p.disabledUntil == null)}
                    title={p.hardened ? t('Blindado: o EMP não o desliga, mas o Mestre pode decidir.', 'Hardened: EMP doesn\'t knock it out, but the GM may decide.') : undefined}>
                    {p.disabledUntil == null ? t('Desligar (EMP)', 'Knock out (EMP)') : t('Religar', 'Back on')}
                  </button>
                )}
              </span>
            ))}
          </div>
        </details>
      )}
    </div>
  );
}
