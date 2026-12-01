import { useRef, useState, type ReactNode } from 'react';
import {
  ArrowLeftRight, BookOpen, Car, CheckCircle2, ChevronLeft, ChevronRight, ChevronsRight, Circle, CircleUser, Crosshair, Gauge, Heart, House,
  ImagePlus, Layers, Maximize2, Plus, Search, Settings, Shield, Square, StickyNote, Trash2, Users, Warehouse, Wrench,
} from 'lucide-react';
import { problemMessage, useCharacterCommand, useCharacterEvents } from '../../api/characters';
import type { CharacterDetail, CharacterRules, GarageReport, UpgradeChoice, VehicleAcquisition, VehicleChoice, VehicleLine } from '../../api/characterTypes';
import { useItemDetail } from '../../api/hooks';
import { seatContext } from '../../api/client';
import { playerApi, tableApi } from '../../api/table';
import { ItemArt } from '../../components/art/ItemArt';
import { Button, IconButton, Modal, NumberInput, Select, Switch } from '../../components/ui/ui';
import { formatEb } from '../../lib/format';
import { PORTRAIT_LIMITS, prepareImage } from '../../lib/portrait';
import { useToast } from '../../state/ToastContext';
import { formatDate } from './characterLabels';
import type { Run } from './CombatPanels';
import type { SheetEditor } from './useSheetEditor';
import { AddVehicleDialog, UpgradeActions, UpgradeDialog, VehicleRulesPanel } from './VehiclePanels';
import { artItem, buyableVehicles, filterAcquire, filterGarage, originLabel, sdpTone, shopDaysLeft, upgradeOriginLabel, vehicleStatus, type GarageFilter } from './vehicles';
import v from './Vehicles.module.css';
import { t, tv } from '../../i18n';

interface Props { detail: CharacterDetail; rules: CharacterRules; editor: SheetEditor }

type CenterTab = 'upgrades' | 'weapons' | 'details' | 'upkeep' | 'history';

// The garage: the Nomad's Family Motorpool (Moto picks), bought vehicles and the HQ crew car, with upgrades,
// damage, repair, mounted weapons, the optional upkeep and the player's own picture or token. Rules and numbers
// come from the API (report.garage, rules.vehicles).
export function VehiclesView({ detail, rules, editor }: Props) {
  const toast = useToast();
  const command = useCharacterCommand(detail.id);
  const run: Run = async (path, body = {}, success) => {
    await editor.flush();
    try {
      const result = await command.mutateAsync({ path, body });
      result.notices.forEach((n) => toast.notify(n, 'info'));
      if (success) toast.notify(success);
      return result;
    } catch (error) {
      toast.notify(problemMessage(error), 'error');
      return null;
    }
  };
  const busy = command.isPending;
  const finalized = detail.sheet.creation.finalized;
  const garage = detail.report.garage;
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [adding, setAdding] = useState<VehicleAcquisition | null>(null);
  const [upgrading, setUpgrading] = useState(false);
  const [tab, setTab] = useState<CenterTab>('upgrades');
  const [rulesOpen, setRulesOpen] = useState(false);
  if (!garage) return null;

  const selected = garage.vehicles.find((x) => x.id === selectedId) ?? garage.vehicles[0] ?? null;
  const loose = detail.report.inventory.filter((i) => i.category === 'Vehicle');
  const family = garage.vehicles.filter((x) => x.origin === 'Family');
  const outCount = garage.allOut ? family.length : family.filter((x) => x.out).length;

  // The player's picture or token: shrunk in the browser, stored like the table's images.
  const upload = async (file: File, field: 'imageMediaId' | 'tokenMediaId') => {
    if (!selected) return;
    try {
      const prepared = await prepareImage(file, PORTRAIT_LIMITS);
      // on a player's screen the GM upload route is closed: the seat sends it through its own one
      const seat = seatContext();
      const media = seat ? await playerApi(seat).uploadMedia(prepared.file) : await tableApi.upload(prepared.file);
      await run('vehicles/state', { vehicleId: selected.id, [field]: media.id },
        field === 'imageMediaId' ? t('Imagem do veículo salva.', 'Vehicle picture saved.') : t('Token do veículo salvo.', 'Vehicle token saved.'));
    } catch (error) {
      toast.notify(error instanceof Error && !('status' in error) ? error.message : problemMessage(error), 'error');
    }
  };

  return (
    <div className={v.page}>
      <section className={`${v.box} ${v.summary}`} aria-label={t('Resumo dos veículos', 'Vehicles summary')}>
        <div className={v.summaryTitle}>
          <Car size={40} strokeWidth={1.5} />
          <div><strong>{t('Veículos', 'Vehicles')}</strong><span>{garage.nomad
            ? t('Veículos da ficha, upgrades, manutenção e a Family Motorpool (Moto).', 'The sheet\'s vehicles, upgrades, upkeep and the Family Motorpool (Moto).')
            : t('Veículos da ficha, upgrades, dano, conserto e manutenção.', 'The sheet\'s vehicles, upgrades, damage, repair and upkeep.')}</span></div>
        </div>
        {garage.nomad ? (
          <>
            <Tile icon={<CircleUser size={26} />} label={t('Moto (Rank)', 'Moto (Rank)')} value={String(garage.motoRank)} />
            <Tile icon={<Layers size={26} />} label={t('Escolhas (usadas/total)', 'Picks (used/total)')} value={`${garage.picksUsed} / ${garage.motoRank}`} />
            <Tile icon={<Car size={26} />} label={t('Veículos na garagem', 'Vehicles in the garage')} value={String(garage.vehicles.length)} />
            <Tile icon={<ArrowLeftRight size={26} />} label={t('Fora (em uso)', 'Out (in use)')} value={family.length > 0 ? `${outCount} / ${family.length}` : '—'} />
          </>
        ) : (
          <>
            <Tile icon={<Car size={26} />} label={t('Veículos na garagem', 'Vehicles in the garage')} value={String(garage.vehicles.length)} />
            <Tile icon={<Wrench size={26} />} label={t('Upgrades instalados', 'Upgrades installed')} value={String(garage.vehicles.reduce((n, x) => n + x.upgrades.length, 0))} />
            <Tile icon={<Layers size={26} />} label={t('Valor da garagem', 'Garage value')} value={formatEb(garage.vehicles.reduce((n, x) => n + (x.price ?? 0), 0))} />
            <Tile icon={<Heart size={26} />} label={t('Danificados', 'Damaged')} value={String(garage.vehicles.filter((x) => x.damaged || x.sdp < x.sdpMax).length)} />
          </>
        )}
        <div className={v.summaryActions}>
          <Button icon={<Warehouse size={15} />} disabled={busy || !finalized} title={finalized ? undefined : t('Depois da criação', 'After creation')} onClick={() => setAdding('Crew')}>{t('Garagem do QG', 'HQ Garage')}</Button>
          <Button icon={<Settings size={15} />} disabled={!selected} onClick={() => setTab('upkeep')}>{t('Manutenção (IR5)', 'Upkeep (IR5)')}</Button>
        </div>
      </section>

      {loose.length > 0 && (
        <section className={v.box}>
          <span className={v.hint}>{t('Veículos comprados antes da garagem existir: mova-os para ter SDP, upgrades e conserto.', 'Vehicles bought before the garage existed: move them to get SDP, upgrades and repair.')}</span>
          <div className={v.row}>
            {loose.map((i) => (
              <Button key={i.instanceId} disabled={busy} icon={<Car size={14} />}
                onClick={() => void run('vehicles/from-inventory', { instanceId: i.instanceId }, t(`${tv(i.name)} foi para a garagem.`, `${tv(i.name)} moved to the garage.`))}>
                {t(`Mover ${tv(i.name)} para a garagem`, `Move ${tv(i.name)} to the garage`)}
              </Button>
            ))}
          </div>
        </section>
      )}

      <div className={v.columns}>
        <GarageColumn garage={garage} selectedId={selected?.id ?? null} onSelect={setSelectedId}
          onAdd={garage.nomad || finalized ? () => setAdding(garage.nomad ? 'Moto' : 'Buy') : undefined} busy={busy} />
        {selected
          ? <VehicleCenter key={selected.id} detail={detail} line={selected} garage={garage} run={run} busy={busy} tab={tab} onTab={setTab}
              onUpgrade={() => setUpgrading(true)} onUpload={upload} />
          : <section className={v.box}><div className={v.empty}>{garage.nomad ? t('Nenhum veículo ainda. Use as escolhas de Moto ao lado para pegar um veículo da família.', 'No vehicles yet. Use the Moto picks on the side to take a Family vehicle.') : t('Nenhum veículo ainda. Adicione um pela garagem.', 'No vehicles yet. Add one from the garage.')}</div></section>}
        <MotoColumn garage={garage} selected={selected} finalized={finalized} run={run} busy={busy} />
      </div>

      <div className={v.footer}>
        <ConditionBox line={selected} rules={rules} />
        <section className={v.box}>
          <div className={v.boxHead}>
            <h3 className={v.boxTitle}><BookOpen size={17} /> {t('Regras e referências', 'Rules and references')}</h3>
            <Button variant="ghost" onClick={() => setRulesOpen(true)}>{t('Ver tabelas', 'See tables')}</Button>
          </div>
          <ul className={v.bullets}>
            {garage.nomad && <li>Moto / Family Motorpool: CP:R p.39, 161–165</li>}
            <li>{t('Upgrades de veículos: CP:R p.163–165 (no mercado: 1.000eb ou 5.000eb)', 'Vehicle upgrades: CP:R p.163–165 (on the market: 1,000eb or 5,000eb)')}</li>
            {garage.nomad && <li>Nomad Access: Black Chrome p.9</li>}
            <li>{t('Comprar veículo: Super Luxury, com Fixer ou Night Market (CP:R p.385)', 'Buying a vehicle: Super Luxury, through a Fixer or Night Market (CP:R p.385)')}</li>
            <li>{t('Combate e conserto: CP:R p.140, 189–192', 'Combat and repair: CP:R p.140, 189–192')}</li>
            <li>{t('Garagem do QG: No Place Like Home p.3', 'HQ Garage: No Place Like Home p.3')}</li>
            <li>{t('Manutenção (opcional): Interface RED 5 p.3–11', 'Upkeep (optional): Interface RED 5 p.3–11')}</li>
            <li>{t('Perseguição (próxima etapa): Hope Reborn p.180–182', 'Chases (next step): Hope Reborn p.180–182')}</li>
          </ul>
        </section>
        <NotesBox key={selected?.id ?? 'none'} line={selected} run={run} />
      </div>

      {adding && <AddVehicleDialog garage={garage} rules={rules.vehicles} finalized={finalized} run={run} busy={busy} initialMode={adding} onClose={() => setAdding(null)} />}
      {upgrading && selected && <UpgradeDialog vehicle={selected} garage={garage} finalized={finalized} run={run} busy={busy} onClose={() => setUpgrading(false)} />}
      {rulesOpen && (
        <Modal open onClose={() => setRulesOpen(false)} title={t('Regras de veículos', 'Vehicle rules')} wide>
          <VehicleRulesPanel rules={rules.vehicles} />
        </Modal>
      )}
    </div>
  );
}

function Tile({ icon, label, value }: { icon: ReactNode; label: string; value: string }) {
  return <div className={v.tile}>{icon}<div><span>{label}</span><strong>{value}</strong></div></div>;
}

function VehicleThumb({ line }: { line: VehicleLine }) {
  if (line.imageUrl) return <div className={v.thumb}><img src={line.imageUrl} alt="" /></div>;
  if (line.tokenUrl) return <div className={v.thumb}><div className={v.thumbToken}><img src={line.tokenUrl} alt="" /></div></div>;
  return <div className={v.thumb}><ItemArt item={artItem(line.itemId, line.type)} size="thumb" /></div>;
}

function StatusBadge({ line }: { line: VehicleLine }) {
  const status = vehicleStatus(line);
  const label = {
    destroyed: t('Destruído', 'Destroyed'), shop: t('Na oficina', 'In the shop'), out: t('Em uso', 'In use'),
    available: t('Disponível', 'Available'), owned: t('Seu', 'Yours'),
  }[status];
  const tone = status === 'destroyed' ? 'bad' : status === 'shop' ? 'warn' : status === 'out' ? 'ok' : undefined;
  return <span className={v.badge} data-tone={tone}>{status === 'out' && <CheckCircle2 size={12} />}{label}</span>;
}

function GarageColumn({ garage, selectedId, onSelect, onAdd, busy }: {
  garage: GarageReport; selectedId: string | null; onSelect: (id: string) => void; onAdd?: () => void; busy: boolean;
}) {
  const [query, setQuery] = useState('');
  const [filter, setFilter] = useState<GarageFilter>('all');
  const list = filterGarage(garage.vehicles, query, filter);
  const filters: { value: GarageFilter; label: string }[] = [
    { value: 'all', label: t('Todos', 'All') },
    ...(garage.nomad ? [{ value: 'family' as const, label: t('Da família', 'Family') }] : []),
    { value: 'owned', label: t('Comprados', 'Bought') },
    { value: 'out', label: t('Em uso', 'In use') },
    { value: 'damaged', label: t('Danificados', 'Damaged') },
  ];
  return (
    <section className={v.box} aria-label={t('Garagem', 'Garage')}>
      <div className={v.boxHead}>
        <h3 className={v.boxTitle}><Warehouse size={17} /> {garage.nomad ? t('Garagem / Family Motorpool', 'Garage / Family Motorpool') : t('Garagem', 'Garage')}</h3>
        <div className={v.boxActions}>
          <span className={v.count}>{t(`${garage.vehicles.length} veículo(s)`, `${garage.vehicles.length} vehicle(s)`)}</span>
          {onAdd && <IconButton label={t('Adicionar veículo', 'Add vehicle')} disabled={busy} onClick={onAdd}><Plus size={16} /></IconButton>}
        </div>
      </div>
      <label className={v.search}>
        <Search size={15} />
        <input value={query} placeholder={t('Buscar veículo…', 'Search vehicle…')} aria-label={t('Buscar veículo', 'Search vehicle')} onChange={(e) => setQuery(e.target.value)} />
      </label>
      <div className={v.filters} role="group" aria-label={t('Filtro', 'Filter')}>
        {filters.map((f) => <button key={f.value} type="button" className={v.filter} aria-pressed={filter === f.value} onClick={() => setFilter(f.value)}>{f.label}</button>)}
      </div>
      {list.length === 0 ? <div className={v.empty}>{garage.vehicles.length === 0 ? t('A garagem está vazia.', 'The garage is empty.') : t('Nenhum veículo nesse filtro.', 'No vehicle in this filter.')}</div> : (
        <ul className={v.list}>
          {list.map((x) => (
            <li key={x.id}>
              <button type="button" className={v.card} aria-pressed={x.id === selectedId} onClick={() => onSelect(x.id)}>
                <VehicleThumb line={x} />
                <span className={v.cardText}>
                  <strong>{tv(x.name)}</strong>
                  <span>{x.name !== x.catalogName ? tv(x.catalogName) : x.classLabel}</span>
                  <span className={v.cardTags}>
                    <span className={v.tag}>{originLabel(x.origin)}{x.origin === 'Family' ? ' (Moto)' : ''}</span>
                    {garage.nomad && x.motoRank != null && <span className={v.tag}>Access {x.motoRank}</span>}
                  </span>
                </span>
                <StatusBadge line={x} />
              </button>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

function VehicleCenter({ detail, line, garage, run, busy, tab, onTab, onUpgrade, onUpload }: {
  detail: CharacterDetail; line: VehicleLine; garage: GarageReport; run: Run; busy: boolean; tab: CenterTab; onTab: (tab: CenterTab) => void;
  onUpgrade: () => void; onUpload: (file: File, field: 'imageMediaId' | 'tokenMediaId') => Promise<void>;
}) {
  const [expanded, setExpanded] = useState<string | null>(null);
  const family = line.origin === 'Family';
  const name = tv(line.name);
  const tabs: { id: CenterTab; label: string }[] = [
    { id: 'upgrades', label: `Upgrades (${line.upgrades.length})` },
    { id: 'weapons', label: t(`Armas (${line.weapons.length + line.mounts.length})`, `Weapons (${line.weapons.length + line.mounts.length})`) },
    { id: 'details', label: t('Detalhes', 'Details') },
    { id: 'upkeep', label: t('Manutenção', 'Upkeep') },
    { id: 'history', label: t('Histórico', 'History') },
  ];
  return (
    <section className={v.box} aria-label={name}>
      <div className={v.vehicleHead}>
        <div>
          <div className={v.vehicleName}><strong>{name}</strong><StatusBadge line={line} /></div>
          <span className={v.vehicleClass}>{line.name !== line.catalogName ? `${tv(line.catalogName)} · ` : ''}{line.classLabel}</span>
        </div>
        <div className={v.boxActions}>
          <span className={v.tag}>{originLabel(line.origin)}{family ? ' (Moto)' : ''}</span>
          {garage.nomad && line.motoRank != null && <span className={v.tag}>Access {line.motoRank}</span>}
          <IconButton label={family ? t('Desfazer escolha de Moto', 'Undo Moto pick') : t('Remover da garagem', 'Remove from the garage')} disabled={busy}
            onClick={() => void run('vehicles/remove', { vehicleId: line.id }, family ? t('Escolha de Moto desfeita.', 'Moto pick undone.') : t(`${name} saiu da garagem.`, `${name} left the garage.`))}>
            <Trash2 size={15} />
          </IconButton>
        </div>
      </div>

      <div className={v.hero}>
        <Gallery line={line} busy={busy} run={run} onUpload={onUpload} onExpand={setExpanded} />
        <div className={v.stats}>
          <h4 className={v.statsTitle}>{t('Estatísticas do veículo', 'Vehicle stats')}</h4>
          <StatRow icon={<Heart size={15} />} label="SDP (HP)" value={`${line.sdp} / ${line.sdpMax}`} cyan />
          <StatRow icon={<Shield size={15} />} label={t('SP (blindagem)', 'SP (armor)')} value={line.sp > 0 ? String(line.sp) : '—'} cyan />
          <StatRow icon={<Users size={15} />} label={t('Lugares', 'Seats')} value={String(line.seats)} />
          <StatRow icon={<ChevronsRight size={15} />} label={t('Movimento (MOVE)', 'Movement (MOVE)')} value={line.move != null ? String(line.move) : '—'} />
          <StatRow icon={<Gauge size={15} />} label={t('Velocidade (MPH)', 'Speed (MPH)')} value={line.mph != null ? String(line.mph) : '—'} />
          <StatRow icon={<Car size={15} />} label={t('Tipo', 'Type')} value={line.classLabel} />
          <StatRow icon={<Square size={15} />} label={t('Vidro blindado', 'Bulletproof glass')} value={line.glassMax > 0 ? `${line.glass} / ${line.glassMax}` : '—'} />
          {line.rooms != null && <StatRow icon={<House size={15} />} label={t('Cômodos', 'Rooms')} value={String(line.rooms)} />}
          {family && !garage.allOut && (
            <div className={v.row} style={{ paddingTop: 8 }}>
              <Switch checked={line.out} onChange={(out) => void run('vehicles/state', { vehicleId: line.id, out })} label={t('Em uso (um por vez)', 'In use (one at a time)')} />
            </div>
          )}
        </div>
      </div>

      <div className={v.tabs} role="tablist">
        {tabs.map((x) => <button key={x.id} type="button" role="tab" aria-selected={tab === x.id} className={v.tabButton} onClick={() => onTab(x.id)}>{x.label}</button>)}
      </div>
      <div className={v.tabBody} role="tabpanel">
        {tab === 'upgrades' && <UpgradesTab line={line} nomad={garage.nomad} run={run} busy={busy} onUpgrade={onUpgrade} />}
        {tab === 'weapons' && <WeaponsTab line={line} run={run} busy={busy} />}
        {tab === 'details' && <DetailsTab line={line} run={run} />}
        {tab === 'upkeep' && <UpkeepTab line={line} run={run} busy={busy} />}
        {tab === 'history' && <HistoryTab detail={detail} line={line} />}
      </div>

      {expanded && (
        <Modal open onClose={() => setExpanded(null)} title={name} wide>
          <img className={v.bigImage} src={expanded} alt={name} />
        </Modal>
      )}
    </section>
  );
}

type Slide = { kind: 'image' | 'token' | 'art'; label: string; url: string | null };

// Own picture, then the token, then the catalog art; the player can send or remove the first two.
function Gallery({ line, busy, run, onUpload, onExpand }: {
  line: VehicleLine; busy: boolean; run: Run; onUpload: (file: File, field: 'imageMediaId' | 'tokenMediaId') => Promise<void>; onExpand: (url: string) => void;
}) {
  const art = useItemDetail(line.itemId).data?.item;
  const slides: Slide[] = [
    ...(line.imageUrl ? [{ kind: 'image' as const, label: t('Imagem própria', 'Own picture'), url: line.imageUrl }] : []),
    ...(line.tokenUrl ? [{ kind: 'token' as const, label: 'Token', url: line.tokenUrl }] : []),
    { kind: 'art', label: t('Catálogo', 'Catalog'), url: art?.imageUrl ?? null },
  ];
  const [index, setIndex] = useState(0);
  const at = Math.min(index, slides.length - 1);
  const slide = slides[at];
  const imageInput = useRef<HTMLInputElement>(null);
  const tokenInput = useRef<HTMLInputElement>(null);
  const pick = (field: 'imageMediaId' | 'tokenMediaId') => (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (file) void onUpload(file, field).then(() => setIndex(0));
  };
  const remove = () => {
    const field = slide.kind === 'image' ? 'imageMediaId' : 'tokenMediaId';
    void run('vehicles/state', { vehicleId: line.id, [field]: '' }, slide.kind === 'image' ? t('Imagem removida.', 'Picture removed.') : t('Token removido.', 'Token removed.'));
    setIndex(0);
  };
  return (
    <div className={v.gallery}>
      {slide.kind === 'image' && slide.url && <img src={slide.url} alt={tv(line.name)} />}
      {slide.kind === 'token' && slide.url && <div className={v.galleryToken}><img src={slide.url} alt={tv(line.name)} /></div>}
      {slide.kind === 'art' && <div className={v.galleryArt}><ItemArt item={art ?? artItem(line.itemId, line.type)} size="detail" /></div>}
      <span className={v.galleryLabel}>{slide.label}</span>
      {slides.length > 1 && (
        <>
          <button type="button" className={`${v.galleryNav} ${v.galleryPrev}`} aria-label={t('Anterior', 'Previous')} onClick={() => setIndex((at - 1 + slides.length) % slides.length)}><ChevronLeft size={16} /></button>
          <button type="button" className={`${v.galleryNav} ${v.galleryNext}`} aria-label={t('Próxima', 'Next')} onClick={() => setIndex((at + 1) % slides.length)}><ChevronRight size={16} /></button>
        </>
      )}
      <span className={v.galleryCounter}>{at + 1} / {slides.length}</span>
      <div className={v.galleryTools}>
        <button type="button" className={v.galleryTool} disabled={busy} onClick={() => imageInput.current?.click()}><ImagePlus size={13} /> {t('Imagem', 'Picture')}</button>
        <button type="button" className={v.galleryTool} disabled={busy} onClick={() => tokenInput.current?.click()}><CircleUser size={13} /> Token</button>
        {slide.kind !== 'art' && <button type="button" className={v.galleryTool} disabled={busy} onClick={remove}><Trash2 size={13} /> {t('Remover', 'Remove')}</button>}
        {slide.url && <button type="button" className={v.galleryTool} aria-label={t('Ampliar', 'Enlarge')} onClick={() => onExpand(slide.url!)}><Maximize2 size={13} /></button>}
      </div>
      <input ref={imageInput} className={v.hidden} type="file" accept="image/png,image/jpeg,image/webp,image/gif" onChange={pick('imageMediaId')} />
      <input ref={tokenInput} className={v.hidden} type="file" accept="image/png,image/jpeg,image/webp,image/gif" onChange={pick('tokenMediaId')} />
    </div>
  );
}

function StatRow({ icon, label, value, cyan }: { icon: ReactNode; label: string; value: string; cyan?: boolean }) {
  return <div className={v.statRow}>{icon}<span>{label}</span><strong data-tone={cyan ? 'cyan' : undefined}>{value}</strong></div>;
}

function UpgradesTab({ line, nomad, run, busy, onUpgrade }: { line: VehicleLine; nomad: boolean; run: Run; busy: boolean; onUpgrade: () => void }) {
  return (
    <>
      <div className={v.tabTools}>
        <span className={v.count}>{t(`${line.upgrades.length} upgrade(s)`, `${line.upgrades.length} upgrade(s)`)}</span>
        <IconButton label={t('Adicionar upgrade', 'Add upgrade')} disabled={busy} onClick={onUpgrade}><Plus size={16} /></IconButton>
      </div>
      {line.upgrades.length === 0 ? <div className={v.empty}>{nomad ? t('Nenhum upgrade. Use o + ou o painel de Moto.', 'No upgrades. Use + or the Moto panel.') : t('Nenhum upgrade. Use o + ou o painel ao lado.', 'No upgrades. Use + or the panel on the side.')}</div> : (
        <table className={v.table}>
          <thead><tr><th>Upgrade</th><th>{t('Efeito', 'Effect')}</th>{nomad && <th>Rank</th>}<th>{t('Origem', 'Origin')}</th><th /></tr></thead>
          <tbody>
            {line.upgrades.map((u, i) => (
              <tr key={u.id ?? `inc-${i}`}>
                <td><span className={v.nameCell}><Wrench size={14} />{tv(u.name)}</span></td>
                <td className={v.effect}>{u.effect ? tv(u.effect) : '—'}</td>
                {nomad && <td className={v.mono}>{u.motoRank ?? '—'}</td>}
                <td><span className={v.origin} data-origin={u.origin}>{upgradeOriginLabel(u.origin)}</span></td>
                <td>
                  {u.id && (
                    <span className={v.iconCell}>
                      <IconButton label={u.origin === 'Moto' ? t(`Desfazer a escolha: ${tv(u.name)}`, `Undo the pick: ${tv(u.name)}`) : t(`Tirar ${tv(u.name)} (sem reembolso)`, `Remove ${tv(u.name)} (no refund)`)}
                        disabled={busy} onClick={() => void run('vehicles/upgrade/remove', { vehicleId: line.id, upgradeId: u.id })}><Trash2 size={14} /></IconButton>
                    </span>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {line.upgrades.some((u) => u.origin === 'Included') && <span className={v.hint}>{t('Os de fábrica já estão nos números do veículo e não saem.', 'Built-in ones are already in the vehicle\'s numbers and can\'t be removed.')}</span>}
      {line.warnings.length > 0 && <ul className={v.warnings}>{line.warnings.map((w) => <li key={w}>{w}</li>)}</ul>}
    </>
  );
}

function WeaponsTab({ line, run, busy }: { line: VehicleLine; run: Run; busy: boolean }) {
  if (line.weapons.length === 0 && line.mounts.length === 0)
    return <div className={v.empty}>{t('Sem armas montadas. Onboard Machine Gun, Flamethrower, Rocket Pod, Melee e o suporte de arma pesada entram como upgrades.', 'No mounted weapons. Onboard Machine Gun, Flamethrower, Rocket Pod, Melee and the heavy weapon mount come as upgrades.')}</div>;
  return (
    <>
      {line.weapons.length > 0 && (
        <table className={v.table}>
          <thead><tr><th>{t('Arma', 'Weapon')}</th><th>{t('Dano', 'Damage')}</th><th>ROF</th><th>{t('Pente', 'Mag')}</th><th>{t('Quem usa', 'Who fires')}</th></tr></thead>
          <tbody>
            {line.weapons.map((w, i) => (
              <tr key={`${w.upgrade}-${i}`}>
                <td><span className={v.nameCell}><Crosshair size={14} />{tv(w.upgrade)}</span><div className={v.hint}>{tv(w.weapon)}{w.note ? ` · ${w.note}` : ''}</div></td>
                <td className={v.mono}>{w.damage ?? '—'}</td>
                <td className={v.mono}>{w.rof ?? '—'}</td>
                <td className={v.mono}>{w.magazine ?? '—'}</td>
                <td>{w.operator === 'driver' ? t('motorista (Ação)', 'driver (Action)') : t('passageiro', 'passenger')}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {line.mounts.map((m) => (
        <div key={m.index} className={v.sub}>
          <h4 className={v.subTitle}>{t(`Suporte de arma pesada ${m.index + 1}`, `Heavy weapon mount ${m.index + 1}`)}</h4>
          <Select value={m.weaponInstanceId ?? ''} disabled={busy} aria-label={t('Arma no suporte', 'Weapon on the mount')}
            onChange={(e) => void run('vehicles/mount', { vehicleId: line.id, index: m.index, weaponInstanceId: e.target.value || null })}>
            <option value="">{t('Vazio', 'Empty')}</option>
            {m.weaponInstanceId && !line.mountCandidates.some((c) => c.instanceId === m.weaponInstanceId) && <option value={m.weaponInstanceId}>{tv(m.weaponName ?? '?')}</option>}
            {line.mountCandidates.map((c) => <option key={c.instanceId} value={c.instanceId}>{tv(c.name)}</option>)}
          </Select>
          <span className={v.hint}>{t('Arma de fogo de duas mãos do inventário; um passageiro dispara e recarrega em movimento (CP:R p.164).', 'A two-handed ranged weapon from the inventory; a passenger fires and reloads on the move (CP:R p.164).')}</span>
        </div>
      ))}
    </>
  );
}

function DetailsTab({ line, run }: { line: VehicleLine; run: Run }) {
  const item = useItemDetail(line.itemId).data?.item;
  const [nickname, setNickname] = useState(line.name === line.catalogName ? '' : line.name);
  const saved = line.name === line.catalogName ? '' : line.name;
  return (
    <>
      <label className={v.row}>
        <span className={v.hint}>{t('Apelido', 'Nickname')}</span>
        <input className={v.textInput} value={nickname} placeholder={tv(line.catalogName)} aria-label={t('Apelido', 'Nickname')}
          onChange={(e) => setNickname(e.target.value)} onBlur={() => { if (nickname !== saved) void run('vehicles/state', { vehicleId: line.id, nickname }); }} />
      </label>
      <div className={v.row}>
        {line.price != null && <span className={v.tag}>{formatEb(line.price)}</span>}
        {line.pickedAtRank != null && <span className={v.tag}>{t(`Escolhido no Moto ${line.pickedAtRank}`, `Picked at Moto ${line.pickedAtRank}`)}</span>}
        {line.source && <span className={v.hint}>{line.source}</span>}
      </div>
      {item?.description && <p className={v.hint} style={{ margin: 0, whiteSpace: 'pre-line' }}>{tv(item.description)}</p>}
      {line.traits.length > 0 && (
        <div className={v.sub}>
          <h4 className={v.subTitle}>{t('Particularidades', 'Special rules')}</h4>
          <ul className={v.bullets}>{line.traits.map((x) => <li key={x}>{x}</li>)}</ul>
        </div>
      )}
    </>
  );
}

function UpkeepTab({ line, run, busy }: { line: VehicleLine; run: Run; busy: boolean }) {
  const [amount, setAmount] = useState<number | null>(5);
  const [glass, setGlass] = useState(false);
  const family = line.origin === 'Family';
  const damage = (sign: 1 | -1) => {
    if (amount) void run('vehicles/damage', { vehicleId: line.id, amount: sign * amount, glass });
  };
  return (
    <>
      <div className={v.sub} style={{ borderTop: 0, paddingTop: 0 }}>
        <h4 className={v.subTitle}>{t('Dano e conserto', 'Damage and repair')}</h4>
        <div className={v.row}>
          <NumberInput value={amount} min={1} max={999} onChange={setAmount} aria-label={t('Quantidade', 'Amount')} />
          <Button disabled={busy || !amount} onClick={() => damage(1)}>{t('Dano', 'Damage')}</Button>
          <Button disabled={busy || !amount} onClick={() => damage(-1)}>{t('Consertar', 'Repair')}</Button>
          {line.glassMax > 0 && <Switch checked={glass} onChange={setGlass} label={t('no vidro blindado', 'on the bulletproof glass')} />}
        </div>
        <span className={v.hint}>{t('Dano que passou do SP. Conserto: Vehicle Tech DV9 (leve, 3 h), DV13 (grave, 1 dia), DV17 (destruído, 1 semana) (CP:R p.140).', 'Damage past SP. Repair: Vehicle Tech DV9 (minor, 3 h), DV13 (major, 1 day), DV17 (destroyed, 1 week) (CP:R p.140).')}</span>
        {family && line.destroyed && (
          <Button variant="primary" disabled={busy} onClick={() => void run('vehicles/family-repair', { vehicleId: line.id }, t('A família vai consertar.', 'The Family will fix it.'))}>
            {t('Conserto da família (500eb, 1 semana)', 'Family repair (500eb, 1 week)')}
          </Button>
        )}
      </div>
      <div className={v.sub}>
        <h4 className={v.subTitle}>{t('Manutenção (Interface RED 5, opcional)', 'Upkeep (Interface RED 5, optional)')}</h4>
        <span className={v.hint}><UpkeepText line={line} /></span>
        <div className={v.row}>
          <Switch checked={line.damaged} onChange={(damaged) => void run('vehicles/state', { vehicleId: line.id, damaged })} label={t('Danificado', 'Damaged')} />
          {!line.upkeep.exempt && (
            <Button disabled={busy} onClick={() => void run('vehicles/state', { vehicleId: line.id, maintained: true }, t('Manutenção registrada.', 'Upkeep logged.'))}>
              {t('Manutenção do mês feita', 'Monthly upkeep done')}
            </Button>
          )}
        </div>
      </div>
    </>
  );
}

function UpkeepText({ line }: { line: VehicleLine }) {
  const u = line.upkeep;
  const last = line.lastMaintenance ? t(` Última: ${line.lastMaintenance}.`, ` Last: ${line.lastMaintenance}.`) : '';
  if (u.exempt) return <>{t('Veículo e upgrades do Moto: a família cuida, sem manutenção.', 'Moto vehicle and upgrades: the Family takes care of it, no upkeep.')}</>;
  if (u.covered) return <>{t(`Valor ${formatEb(u.value)}: o estilo de vida cobre.`, `Value ${formatEb(u.value)}: the Lifestyle covers it.`)}{last}</>;
  return <>{t(`Valor ${formatEb(u.value)}: teste mensal de Vehicle Tech DV${u.dv} (${u.time}), ou estilo de vida ${u.lifestyle} ou melhor.`,
    `Value ${formatEb(u.value)}: monthly Vehicle Tech check DV${u.dv} (${u.time}), or a ${u.lifestyle} Lifestyle or better.`)}{last}</>;
}

function HistoryTab({ detail, line }: { detail: CharacterDetail; line: VehicleLine }) {
  const events = useCharacterEvents(detail.id).data ?? [];
  const names = [line.name, line.catalogName];
  const mine = events.filter((e) => e.action.startsWith('vehicle') && names.some((n) => e.description.includes(n))).slice(0, 30);
  if (mine.length === 0) return <div className={v.empty}>{t('Nada registrado ainda.', 'Nothing logged yet.')}</div>;
  return (
    <table className={v.table}>
      <tbody>{mine.map((e) => <tr key={e.id}><td className={v.mono} style={{ whiteSpace: 'nowrap' }}>{formatDate(e.createdAt)}</td><td>{e.description}</td></tr>)}</tbody>
    </table>
  );
}

type AcquireTab = 'stock' | 'upgrades' | 'named' | 'buy';

function MotoColumn({ garage, selected, finalized, run, busy }: { garage: GarageReport; selected: VehicleLine | null; finalized: boolean; run: Run; busy: boolean }) {
  const [tab, setTab] = useState<AcquireTab>(garage.nomad ? 'stock' : 'buy');
  const [upTo, setUpTo] = useState<'rank' | 'all'>(garage.nomad ? 'rank' : 'all');
  const [query, setQuery] = useState('');
  const limit = upTo === 'rank' && garage.nomad ? garage.motoRank : 99;
  const vehicles = garage.nomad ? filterAcquire(garage.catalog, tab === 'stock', limit) : buyableVehicles(garage.catalog, query);
  const upgrades = (selected?.upgradeOptions ?? []).filter((u) => (u.motoRank ?? 99) <= limit || upTo === 'all');
  const slots = Array.from({ length: Math.max(garage.motoRank, garage.picks.length) }, (_, i) => garage.picks[i] ?? null);
  const shown = tab === 'upgrades' ? upgrades.length : vehicles.length;
  return (
    <div className={v.page}>
      {garage.nomad && (
        <section className={v.box} aria-label="Moto">
          <div className={v.boxHead}>
            <h3 className={v.boxTitle}><Car size={17} /> Moto (Family Motorpool)</h3>
            <span className={v.badge} data-tone="ok">Rank {garage.motoRank}</span>
          </div>
          <span className={v.motoNote}>{t('A cada Rank de Moto, 1 escolha: um veículo de série de Rank ≤ Moto ou um upgrade de Rank ≤ Moto num veículo da família.', 'Each Moto Rank, 1 pick: a stock vehicle of Rank ≤ Moto or an upgrade of Rank ≤ Moto on a Family vehicle.')}</span>
          <div className={v.picks}>
            <div className={v.picksHead}><span>{t('Escolhas do Moto', 'Moto picks')}</span><span>{t(`${garage.picksUsed} / ${garage.motoRank} usadas`, `${garage.picksUsed} / ${garage.motoRank} used`)}</span></div>
            {slots.map((p, i) => (
              <div key={i} className={v.pick} data-free={p == null}>
                {p?.kind === 'upgrade' ? <Wrench size={15} /> : <Car size={15} />}
                <span>{i + 1}. {p == null ? t('Escolha livre', 'Free pick')
                  : p.kind === 'vehicle' ? t(`Veículo: ${tv(p.name)}`, `Vehicle: ${tv(p.name)}`) : t(`Upgrade: ${tv(p.name)} (${tv(p.vehicleName)})`, `Upgrade: ${tv(p.name)} (${tv(p.vehicleName)})`)}</span>
                {p == null ? <Circle size={15} /> : <CheckCircle2 size={15} />}
              </div>
            ))}
          </div>
          {garage.warnings.length > 0 && <ul className={v.warnings}>{garage.warnings.map((w) => <li key={w}>{w}</li>)}</ul>}
        </section>
      )}

      <section className={v.box} aria-label={t('Obter veículo ou upgrade', 'Get a vehicle or upgrade')}>
        <div className={v.boxHead}>
          <h3 className={v.boxTitle}><Plus size={17} /> {garage.nomad ? t('Obter veículo / upgrade', 'Get vehicle / upgrade') : t('Comprar veículo / upgrade', 'Buy vehicle / upgrade')}</h3>
          {garage.nomad && (
            <Select value={upTo} aria-label={t('Filtro de Rank', 'Rank filter')} onChange={(e) => setUpTo(e.target.value as 'rank' | 'all')}>
              <option value="rank">Rank ≤ {garage.motoRank}</option>
              <option value="all">{t('Todos', 'All')}</option>
            </Select>
          )}
        </div>
        <div className={v.filters} role="tablist">
          {garage.nomad
            ? <button type="button" role="tab" className={v.filter} aria-pressed={tab === 'stock'} onClick={() => setTab('stock')}>{t('Veículos de série', 'Stock vehicles')}</button>
            : <button type="button" role="tab" className={v.filter} aria-pressed={tab === 'buy'} onClick={() => setTab('buy')}>{t('Veículos', 'Vehicles')}</button>}
          <button type="button" role="tab" className={v.filter} aria-pressed={tab === 'upgrades'} onClick={() => setTab('upgrades')}>Upgrades</button>
          {garage.nomad && <button type="button" role="tab" className={v.filter} aria-pressed={tab === 'named'} onClick={() => setTab('named')}>Nomad Access</button>}
        </div>
        {!garage.nomad && tab === 'buy' && (
          <>
            <label className={v.search}>
              <Search size={15} />
              <input value={query} placeholder={t('Buscar veículo…', 'Search vehicle…')} aria-label={t('Buscar veículo para comprar', 'Search vehicle to buy')} onChange={(e) => setQuery(e.target.value)} />
            </label>
            <span className={v.hint}>{finalized
              ? t('Veículos são Super Luxury: com um Fixer ou Night Market (CP:R p.385). Sai do saldo.', 'Vehicles are Super Luxury: through a Fixer or Night Market (CP:R p.385). Paid from the balance.')
              : t('Veículos se compram depois da criação.', 'Vehicles are bought after creation.')}</span>
          </>
        )}
        {tab === 'upgrades' ? (
          !selected ? <div className={v.empty}>{t('Escolha um veículo na garagem para ver os upgrades.', 'Pick a vehicle in the garage to see its upgrades.')}</div> : (
            <ul className={v.choices}>
              {upgrades.map((u) => <UpgradeRow key={u.itemId} u={u} vehicle={selected} garage={garage} finalized={finalized} run={run} busy={busy} />)}
            </ul>
          )
        ) : (
          <ul className={v.choices}>
            {vehicles.map((c) => <VehicleRow key={c.itemId} c={c} garage={garage} finalized={finalized} run={run} busy={busy} />)}
          </ul>
        )}
        <span className={v.listFoot}>
          {tab === 'upgrades' && selected ? t(`${shown} upgrade(s) para ${tv(selected.name)}`, `${shown} upgrade(s) for ${tv(selected.name)}`)
            : t(`Exibindo ${shown} veículo(s)${garage.nomad && limit < 99 ? ` (Rank ≤ ${limit})` : ''}`, `Showing ${shown} vehicle(s)${garage.nomad && limit < 99 ? ` (Rank ≤ ${limit})` : ''}`)}
        </span>
      </section>
    </div>
  );
}

function VehicleRow({ c, garage, finalized, run, busy }: { c: VehicleChoice; garage: GarageReport; finalized: boolean; run: Run; busy: boolean }) {
  const moto = garage.nomad;
  const can = moto ? c.canPick : finalized && c.price != null;
  const add = () => void run('vehicles/add', { itemId: c.itemId, mode: moto ? 'Moto' : 'Buy' }, t(`${tv(c.name)} na garagem.`, `${tv(c.name)} in the garage.`));
  return (
    <li className={v.choice} data-blocked={!can}>
      <div className={v.choiceThumb}><ItemArt item={artItem(c.itemId, c.type)} size="thumb" /></div>
      <span className={v.choiceText}>
        <strong>{tv(c.name)}</strong>
        <span title={c.reason ?? undefined}>{c.classLabel}{c.sdp != null ? ` · ${c.sdp} SDP` : ''}{c.move != null ? ` · ${c.move} MOVE` : ''}{!moto && c.price != null ? ` · ${formatEb(c.price)}` : ''}</span>
      </span>
      {moto ? <span className={v.rank}>{c.motoRank != null ? `R${c.motoRank}` : 'N/A'}</span> : <span />}
      <button type="button" className={v.pickButton} disabled={busy || !can} title={moto ? c.reason ?? undefined : undefined} onClick={add}>
        {moto ? t('Escolher', 'Pick') : t('Comprar', 'Buy')}
      </button>
    </li>
  );
}

function UpgradeRow({ u, vehicle, garage, finalized, run, busy }: { u: UpgradeChoice; vehicle: VehicleLine; garage: GarageReport; finalized: boolean; run: Run; busy: boolean }) {
  return (
    <li className={v.choice} data-blocked={u.blocker != null}>
      <div className={v.choiceThumb}><ItemArt item={{ id: u.itemId, category: 'vehicle-upgrades', subtype: { value: 'Vehicle', label: '' }, attributes: {}, manufacturer: null, imageUrl: null }} size="thumb" /></div>
      <span className={v.choiceText}>
        <strong>{tv(u.name)}{u.count > 0 ? ` ×${u.count}` : ''}</strong>
        <span title={u.blocker ?? u.motoReason ?? undefined}>{u.blocker ?? (vehicle.origin === 'Family' && garage.nomad && !u.moto ? u.motoReason : u.source) ?? ''}</span>
      </span>
      {garage.nomad ? <span className={v.rank}>{u.motoRank != null ? `R${u.motoRank}` : 'Tech'}</span> : <span />}
      <span />
      <UpgradeActions u={u} vehicle={vehicle} garage={garage} finalized={finalized} run={run} busy={busy} compact />
    </li>
  );
}

function ConditionBox({ line, rules }: { line: VehicleLine | null; rules: CharacterRules }) {
  const vr = rules.vehicles;
  return (
    <section className={v.box} aria-label={t('Condição e manutenção', 'Condition and upkeep')}>
      <div className={v.boxHead}><h3 className={v.boxTitle}><Settings size={17} /> {t('Condição e manutenção', 'Condition and upkeep')}</h3></div>
      {!line ? <div className={v.empty}>{t('Nenhum veículo escolhido.', 'No vehicle selected.')}</div> : (
        <div className={v.condition}>
          <div className={v.conditionPart}>
            <span className={v.conditionHead}><Heart size={16} /> {t('Condição do veículo', 'Vehicle condition')}</span>
            <div className={v.barRow}>
              <span className={v.bar} data-tone={sdpTone(line)}><span style={{ width: `${line.sdpMax > 0 ? (100 * line.sdp) / line.sdpMax : 0}%` }} /></span>
              <span className={v.mono}>{line.sdp} / {line.sdpMax} ({line.sdpMax > 0 ? Math.round((100 * line.sdp) / line.sdpMax) : 0}%)</span>
            </div>
            {line.damaged && <span className={v.reason}>{t('Danificado (Interface RED 5 p.4).', 'Damaged (Interface RED 5 p.4).')}</span>}
            {shopDaysLeft(line.inShopUntil) > 0 && <span className={v.reason}>{t(`Na oficina da família por mais ${shopDaysLeft(line.inShopUntil)} dia(s).`, `In the Family shop for ${shopDaysLeft(line.inShopUntil)} more day(s).`)}</span>}
          </div>
          <div className={v.conditionPart}>
            <span className={v.conditionHead}><Wrench size={16} /> {t('Manutenção (IR5)', 'Upkeep (IR5)')}</span>
            <span className={v.hint}><UpkeepText line={line} /></span>
            {line.origin === 'Family' && vr && (
              <span className={v.hint}>{t(`Destruído: a família conserta em ${vr.familyRepairDays} dias por ${formatEb(vr.familyRepairFee)}.`, `Destroyed: the Family fixes it in ${vr.familyRepairDays} days for ${formatEb(vr.familyRepairFee)}.`)}</span>
            )}
          </div>
        </div>
      )}
    </section>
  );
}

function NotesBox({ line, run }: { line: VehicleLine | null; run: Run }) {
  const [notes, setNotes] = useState(line?.notes ?? '');
  return (
    <section className={v.box} aria-label={t('Notas do veículo', 'Vehicle notes')}>
      <div className={v.boxHead}><h3 className={v.boxTitle}><StickyNote size={17} /> {t('Notas do veículo', 'Vehicle notes')}</h3></div>
      <textarea className={v.notes} value={notes} disabled={!line} aria-label={t('Notas do veículo', 'Vehicle notes')}
        placeholder={t('Anotações, uso na campanha, modificações caseiras…', 'Notes, campaign use, home-made mods…')}
        onChange={(e) => setNotes(e.target.value)}
        onBlur={() => { if (line && notes !== (line.notes ?? '')) void run('vehicles/state', { vehicleId: line.id, notes }); }} />
    </section>
  );
}
