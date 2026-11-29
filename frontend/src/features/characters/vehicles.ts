import type { UpgradeChoice, VehicleChoice, VehicleLine, VehicleOrigin, VehicleUpgradeOrigin } from '../../api/characterTypes';
import type { Item } from '../../api/types';
import { t } from '../../i18n';

export function originLabel(origin: VehicleOrigin): string {
  return origin === 'Family' ? t('Família', 'Family') : origin === 'Crew' ? t('Equipe (QG)', 'Crew (HQ)') : t('Próprio', 'Owned');
}

export function upgradeOriginLabel(origin: VehicleUpgradeOrigin): string {
  switch (origin) {
    case 'Included': return t('de fábrica', 'built in');
    case 'Moto': return 'Moto';
    case 'Bought': return t('comprado', 'bought');
    case 'Tech': return 'Tech';
    default: return t('presente', 'gift');
  }
}

/** ok above half, warn up to a quarter, bad below (and at 0, destroyed). */
export function sdpTone(line: Pick<VehicleLine, 'sdp' | 'sdpMax'>): 'ok' | 'warn' | 'bad' {
  if (line.sdpMax <= 0) return 'ok';
  const ratio = line.sdp / line.sdpMax;
  return ratio > 0.5 ? 'ok' : ratio > 0.25 ? 'warn' : 'bad';
}

/** Catalog vehicles matching the search, Moto-pickable ones first when picking through Moto. */
export function filterVehicles(list: VehicleChoice[], query: string, moto: boolean): VehicleChoice[] {
  const q = query.trim().toLowerCase();
  const found = list.filter((v) => !q || v.name.toLowerCase().includes(q) || v.classLabel.toLowerCase().includes(q));
  if (!moto) return found;
  return found.filter((v) => v.motoRank != null).sort((a, b) => Number(b.canPick) - Number(a.canPick) || (a.motoRank ?? 99) - (b.motoRank ?? 99));
}

/** Upgrades that can still go on (any way), then the blocked ones; each group by Moto Rank. */
export function sortUpgrades(list: UpgradeChoice[], query: string): UpgradeChoice[] {
  const q = query.trim().toLowerCase();
  return list
    .filter((u) => !q || u.name.toLowerCase().includes(q))
    .sort((a, b) => Number(a.blocker != null) - Number(b.blocker != null) || (a.motoRank ?? 99) - (b.motoRank ?? 99) || a.name.localeCompare(b.name));
}

/** What ItemArt needs to draw a vehicle silhouette without loading the catalog item. */
export function artItem(id: number, type: string): Pick<Item, 'id' | 'category' | 'subtype' | 'attributes' | 'manufacturer' | 'imageUrl'> {
  return { id, category: 'vehicles', subtype: { value: type, label: type }, attributes: {}, manufacturer: null, imageUrl: null };
}

export type GarageFilter = 'all' | 'family' | 'owned' | 'out' | 'damaged';

/** destroyed > in the Family shop > out with the Nomad > available at the Family; bought and crew cars are just "owned". */
export function vehicleStatus(line: Pick<VehicleLine, 'destroyed' | 'inShopUntil' | 'origin' | 'out'>, today: Date = new Date()): 'destroyed' | 'shop' | 'out' | 'available' | 'owned' {
  if (line.destroyed) return 'destroyed';
  if (shopDaysLeft(line.inShopUntil, today) > 0) return 'shop';
  if (line.origin !== 'Family') return 'owned';
  return line.out ? 'out' : 'available';
}

export function filterGarage(list: VehicleLine[], query: string, filter: GarageFilter): VehicleLine[] {
  const q = query.trim().toLowerCase();
  return list.filter((x) => (!q || x.name.toLowerCase().includes(q) || x.catalogName.toLowerCase().includes(q) || x.classLabel.toLowerCase().includes(q))
    && (filter === 'all'
      || (filter === 'family' && x.origin === 'Family')
      || (filter === 'owned' && x.origin !== 'Family')
      || (filter === 'out' && x.out && !x.destroyed)
      || (filter === 'damaged' && (x.damaged || x.sdp < x.sdpMax))));
}

/** Stock (core Motorpool) or named vehicles up to a Moto Rank; limit 99 = everything, N/A ones included. */
export function filterAcquire(list: VehicleChoice[], stock: boolean, limit: number): VehicleChoice[] {
  return list.filter((c) => c.stock === stock && (limit >= 99 || (c.motoRank != null && c.motoRank <= limit)));
}

/** Vehicles to buy (not a Nomad): matching the search, cheapest first, the ones without a price last. */
export function buyableVehicles(list: VehicleChoice[], query: string): VehicleChoice[] {
  const q = query.trim().toLowerCase();
  return list
    .filter((c) => !q || c.name.toLowerCase().includes(q) || c.classLabel.toLowerCase().includes(q))
    .sort((a, b) => (a.price ?? Number.MAX_SAFE_INTEGER) - (b.price ?? Number.MAX_SAFE_INTEGER) || a.name.localeCompare(b.name));
}

/** Days left in the Family shop (0 = ready), from today's date. */
export function shopDaysLeft(inShopUntil: string | null, today: Date = new Date()): number {
  if (!inShopUntil) return 0;
  const end = new Date(`${inShopUntil}T00:00:00`);
  const start = new Date(today.getFullYear(), today.getMonth(), today.getDate());
  return Math.max(0, Math.round((end.getTime() - start.getTime()) / 86_400_000));
}
