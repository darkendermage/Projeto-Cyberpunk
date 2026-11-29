import { useState } from 'react';
import type { GarageReport, UpgradeChoice, VehicleAcquisition, VehicleLine, VehicleRules } from '../../api/characterTypes';
import { Button, Modal, Segmented, Select } from '../../components/ui/ui';
import { formatEb } from '../../lib/format';
import type { Run } from './CombatPanels';
import { filterVehicles, sortUpgrades } from './vehicles';
import v from './Vehicles.module.css';
import { t, tv } from '../../i18n';

/** A new vehicle: a Moto pick (Nomad), bought with eb, the HQ crew car or given at no cost. */
export function AddVehicleDialog({ garage, rules, finalized, run, busy, onClose, initialMode }: {
  garage: GarageReport; rules: VehicleRules | null | undefined; finalized: boolean; run: Run; busy: boolean; onClose: () => void;
  initialMode?: VehicleAcquisition;
}) {
  const modes: { value: VehicleAcquisition; label: string }[] = [
    ...(garage.nomad ? [{ value: 'Moto' as const, label: t('Moto (família)', 'Moto (Family)') }] : []),
    ...(finalized ? [{ value: 'Buy' as const, label: t('Comprar', 'Buy') }, { value: 'Crew' as const, label: t('Garagem do QG', 'HQ Garage') }, { value: 'Gift' as const, label: t('Sem custo', 'At no cost') }] : []),
  ];
  const [mode, setMode] = useState<VehicleAcquisition>(modes.some((m) => m.value === initialMode) ? initialMode! : modes[0]?.value ?? 'Moto');
  const [query, setQuery] = useState('');
  const [nickname, setNickname] = useState('');
  const list = filterVehicles(garage.catalog, query, mode === 'Moto');
  const add = async (itemId: number, name: string) => {
    const done = await run('vehicles/add', { itemId, mode, nickname: nickname.trim() || null }, t(`${name} na garagem.`, `${name} in the garage.`));
    if (done) onClose();
  };
  const hint = mode === 'Moto'
    ? t(`Escolhas livres: ${garage.picksFree} de ${garage.motoRank}. Cada Rank dá um veículo ou um upgrade (${rules?.motoSource ?? 'CP:R p.161'}).`,
      `Free picks: ${garage.picksFree} of ${garage.motoRank}. Each Rank gives a vehicle or an upgrade (${rules?.motoSource ?? 'CP:R p.161'}).`)
    : mode === 'Buy' ? t('Veículos são Super Luxury: com um Fixer ou Night Market (CP:R p.385). Sai do saldo.', 'Vehicles are Super Luxury: through a Fixer or Night Market (CP:R p.385). Paid from the balance.')
      : mode === 'Crew' ? (rules?.hqGarageNote ?? '')
        : t('Saque, presente ou decisão do Mestre: nada é cobrado.', 'Loot, a gift or the GM\'s call: nothing is charged.');

  return (
    <Modal open onClose={onClose} title={t('Adicionar veículo', 'Add vehicle')} wide>
      <div className={v.dialog}>
        {modes.length > 1 && <Segmented value={mode} options={modes} onChange={setMode} ariaLabel={t('Como o veículo chega', 'How the vehicle arrives')} size="sm" />}
        <span className={v.hint}>{hint}</span>
        <div className={v.row}>
          <input className={v.textInput} value={query} placeholder={t('Buscar veículo…', 'Search vehicle…')} aria-label={t('Buscar veículo', 'Search vehicle')} onChange={(e) => setQuery(e.target.value)} />
          <input className={v.textInput} value={nickname} placeholder={t('Apelido (opcional)', 'Nickname (optional)')} aria-label={t('Apelido', 'Nickname')} onChange={(e) => setNickname(e.target.value)} />
        </div>
        <ul className={v.options}>
          {list.map((c) => {
            const blocked = mode === 'Moto' ? !c.canPick : mode === 'Buy' && c.price == null;
            return (
              <li key={c.itemId} className={v.option} data-blocked={blocked}>
                <span className={v.optionName}>
                  <strong>{tv(c.name)}</strong>
                  <span className={v.cardMeta}>
                    <span>{c.classLabel}</span>
                    {c.motoRank != null && <span>Moto {c.motoRank}</span>}
                    {c.sdp != null && <span>{c.sdp} SDP</span>}
                    {c.sp != null && <span>SP {c.sp}</span>}
                    {c.move != null && <span>{c.move} MOVE</span>}
                    {c.seats != null && <span>{t(`${c.seats} lugares`, `${c.seats} seats`)}</span>}
                    {c.source && <span>{c.source}</span>}
                  </span>
                  {mode === 'Moto' && c.reason && <span className={v.reason}>{c.reason}</span>}
                </span>
                <span className={v.optionActions}>
                  {mode === 'Buy' && <span className={v.mono}>{formatEb(c.price)}</span>}
                  <Button variant={blocked ? 'outline' : 'primary'} disabled={busy || blocked} onClick={() => void add(c.itemId, tv(c.name))}>
                    {mode === 'Moto' ? t('Escolher', 'Pick') : mode === 'Buy' ? t('Comprar', 'Buy') : t('Adicionar', 'Add')}
                  </Button>
                </span>
              </li>
            );
          })}
          {list.length === 0 && <li className={v.empty}>{t('Nenhum veículo encontrado.', 'No vehicle found.')}</li>}
        </ul>
      </div>
    </Modal>
  );
}

/** What can still go on the vehicle and how: Moto pick, bought, by a Tech or at no cost. */
/** The ways to put one upgrade on: Moto pick, bought, by a Tech or at no cost (plus the free weapon of the first mount). */
export function UpgradeActions({ u, vehicle, garage, finalized, run, busy, compact }: {
  u: UpgradeChoice; vehicle: VehicleLine; garage: GarageReport; finalized: boolean; run: Run; busy: boolean; compact?: boolean;
}) {
  const [free, setFree] = useState<number | null>(null);
  const family = vehicle.origin === 'Family';
  const add = (mode: 'Moto' | 'Buy' | 'Tech' | 'Gift') =>
    void run('vehicles/upgrade', { vehicleId: vehicle.id, itemId: u.itemId, mode, freeWeaponItemId: u.freeWeapons.length > 0 ? free : null },
      t(`${tv(u.name)} instalado.`, `${tv(u.name)} installed.`));
  return (
    <span className={compact ? v.upgradeActions : v.optionActions}>
      {u.freeWeapons.length > 0 && !u.blocker && (
        <Select value={free ?? ''} aria-label={t('Arma que vem com o suporte', 'Weapon that comes with the mount')} onChange={(e) => setFree(e.target.value ? Number(e.target.value) : null)}>
          <option value="">{t('Sem arma de brinde (CP:R p.164)', 'No free weapon (CP:R p.164)')}</option>
          {u.freeWeapons.map((w) => <option key={w.itemId} value={w.itemId}>{tv(w.name)}</option>)}
        </Select>
      )}
      {family && garage.nomad && (
        <Button variant={u.moto ? 'primary' : 'outline'} disabled={busy || !u.moto} title={u.motoReason ?? undefined} onClick={() => add('Moto')}>{compact ? t('Escolher', 'Pick') : 'Moto'}</Button>
      )}
      {finalized && <Button disabled={busy || !u.buy} title={u.blocker ?? undefined} onClick={() => add('Buy')}>{formatEb(u.buyPrice)}</Button>}
      {finalized && (
        <Button disabled={busy || !u.tech} title={u.tech ? t(`Upgrade de Tech: DV${u.techDv}`, `Tech upgrade: DV${u.techDv}`) : undefined} onClick={() => add('Tech')}>
          Tech {formatEb(u.techPrice)}
        </Button>
      )}
      {finalized && !compact && <Button variant="ghost" disabled={busy || u.blocker != null} onClick={() => add('Gift')}>{t('Sem custo', 'Free')}</Button>}
    </span>
  );
}

export function UpgradeDialog({ vehicle, garage, finalized, run, busy, onClose }: {
  vehicle: VehicleLine; garage: GarageReport; finalized: boolean; run: Run; busy: boolean; onClose: () => void;
}) {
  const [query, setQuery] = useState('');
  const list = sortUpgrades(vehicle.upgradeOptions, query);
  const family = vehicle.origin === 'Family';
  return (
    <Modal open onClose={onClose} title={t(`Upgrades de ${tv(vehicle.name)}`, `${tv(vehicle.name)} upgrades`)} wide>
      <div className={v.dialog}>
        <span className={v.hint}>
          {family && garage.nomad
            ? t(`Escolhas de Moto livres: ${garage.picksFree}. Upgrades vão uma vez por veículo, salvo indicação (CP:R p.163).`, `Free Moto picks: ${garage.picksFree}. Upgrades go once per vehicle unless noted (CP:R p.163).`)
            : t('Upgrades vão uma vez por veículo, salvo indicação (CP:R p.163). No mercado: 1.000eb (Rank 1) ou 5.000eb.', 'Upgrades go once per vehicle unless noted (CP:R p.163). On the market: 1,000eb (Rank 1) or 5,000eb.')}
        </span>
        <input className={v.textInput} value={query} placeholder={t('Buscar upgrade…', 'Search upgrade…')} aria-label={t('Buscar upgrade', 'Search upgrade')} onChange={(e) => setQuery(e.target.value)} />
        <ul className={v.options}>
          {list.map((u) => (
            <li key={u.itemId} className={v.option} data-blocked={u.blocker != null}>
              <span className={v.optionName}>
                <strong>{tv(u.name)}{u.count > 0 && <span className={v.mono}> ×{u.count}</span>}</strong>
                <span className={v.cardMeta}>
                  {u.motoRank != null ? <span>Moto {u.motoRank}</span> : <span>{u.invented ? t('inventado (Tech)', 'invented (Tech)') : t('fora do Moto', 'not from Moto')}</span>}
                  {u.source && <span>{u.source}</span>}
                </span>
                {u.blocker ? <span className={v.reason}>{u.blocker}</span>
                  : family && garage.nomad && !u.moto && u.motoReason ? <span className={v.reason}>{u.motoReason}</span> : null}
              </span>
              <UpgradeActions u={u} vehicle={vehicle} garage={garage} finalized={finalized} run={run} busy={busy} />
            </li>
          ))}
          {list.length === 0 && <li className={v.empty}>{t('Nenhum upgrade serve neste veículo.', 'No upgrade fits this vehicle.')}</li>}
        </ul>
      </div>
    </Modal>
  );
}

/** The rules behind the tab, with book pages. */
export function VehicleRulesPanel({ rules }: { rules: VehicleRules | null | undefined }) {
  if (!rules) return null;
  return (
    <div className={v.detail}>
        <section className={v.section}>
          <h4 className={v.sectionTitle}>Family Motorpool ({rules.motoSource})</h4>
          <span>{rules.motoNote}</span>
          {rules.oneOutNote && <span className={v.cardMeta}>{rules.oneOutNote}</span>}
          <span className={v.cardMeta}>
            {t(`Destruído: a família conserta em ${rules.familyRepairDays} dias por ${formatEb(rules.familyRepairFee)} (${rules.familyRepairSource}). Rank ${rules.allOutRank}: todos os veículos fora, veículos novos a preço de mercado e upgrades a ${formatEb(rules.rank10UpgradePrice)}.`,
              `Destroyed: the Family fixes it in ${rules.familyRepairDays} days for ${formatEb(rules.familyRepairFee)} (${rules.familyRepairSource}). Rank ${rules.allOutRank}: every vehicle out, new vehicles at market price and upgrades at ${formatEb(rules.rank10UpgradePrice)}.`)}
          </span>
          <table className={v.table}>
            <thead><tr><th>Moto</th><th>{t('Veículos de série', 'Stock vehicles')}</th></tr></thead>
            <tbody>{rules.tiers.map((tier) => <tr key={tier.min}><td className={v.mono}>{tier.min}–{tier.max}</td><td>{tier.vehicles.map(tv).join(', ')}</td></tr>)}</tbody>
          </table>
          <span className={v.cardMeta}>{t('Veículos nomeados dos suplementos: Nomad Access no lugar do Rank, já com os upgrades de fábrica (Black Chrome p.9).', 'Named vehicles from the supplements: Nomad Access instead of the Rank, with their built-in upgrades (Black Chrome p.9).')}</span>
        </section>
        <section className={v.section}>
          <h4 className={v.sectionTitle}>{t('Conserto', 'Repair')} ({rules.repairSource})</h4>
          <span>{rules.repairNote}</span>
          <table className={v.table}>
            <thead><tr><th>{t('Dano', 'Damage')}</th><th>DV</th><th>{t('Tempo', 'Time')}</th></tr></thead>
            <tbody>{rules.repairLevels.map((l) => <tr key={l.id}><td>{l.label}</td><td className={v.mono}>{l.dv}</td><td>{l.time}</td></tr>)}</tbody>
          </table>
        </section>
        <section className={v.section}>
          <h4 className={v.sectionTitle}>Tech ({rules.techSource})</h4>
          <span>{rules.techNote}</span>
        </section>
        <section className={v.section}>
          <h4 className={v.sectionTitle}>{t('Manutenção (opcional)', 'Upkeep (optional)')} — {rules.maintenanceSource}</h4>
          <span>{rules.maintenanceNote}</span>
          <table className={v.table}>
            <thead><tr><th>d6</th><th>{t('Mau funcionamento', 'Malfunction')}</th></tr></thead>
            <tbody>{rules.malfunctions.map((m) => <tr key={m.roll}><td className={v.mono}>{m.roll}</td><td>{m.text}</td></tr>)}</tbody>
          </table>
        </section>
        <section className={v.section}>
          <h4 className={v.sectionTitle}>{t('Garagem do QG', 'HQ Garage')} ({rules.hqGarageSource})</h4>
          <span>{rules.hqGarageNote}</span>
        </section>
        <section className={v.section}>
          <h4 className={v.sectionTitle}>{t('Perseguição (Hope Reborn p.180-182)', 'Chases (Hope Reborn p.180-182)')}</h4>
          <span>{t('Grade de 8 faixas de distância; no fim da rodada cada motorista testa a posição pelo MOVE (60: DV13, 40: DV15, 20: DV17, 15: DV21, 10: DV24, 8: DV29) e manobras como NOS (DV13), PIT (DV15), Pull-Ahead (DV17), Pull-In Close (DV13) e Ramming (DV17). Fica para a mesa numa próxima etapa.',
            'An 8-band distance grid; at the end of each round every driver makes a Positioning Check by MOVE (60: DV13, 40: DV15, 20: DV17, 15: DV21, 10: DV24, 8: DV29) and maneuvers such as NOS (DV13), PIT (DV15), Pull-Ahead (DV17), Pull-In Close (DV13) and Ramming (DV17). Coming to the table in a later step.')}</span>
        </section>
    </div>
  );
}
