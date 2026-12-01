import type { PlayerMarket, PlayerMarketListing } from '../../api/tableTypes';

export interface StallGroup {
  code: string;
  label: string;
  listings: PlayerMarketListing[];
}

const fold = (s: string) => s.normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase();

/** Search by name, manufacturer or category, accents and case ignored. */
export function matchesListing(listing: PlayerMarketListing, q: string): boolean {
  const needle = fold(q.trim());
  if (!needle) return true;
  return [listing.name, listing.manufacturer, listing.categoryKey].some((v) => v != null && fold(v).includes(needle));
}

/** Listings under their stall, in the market's stall order; a stall with nothing left is dropped. */
export function groupByStall(market: Pick<PlayerMarket, 'stalls'>, listings: PlayerMarketListing[]): StallGroup[] {
  const order = [...market.stalls].sort((a, b) => a.number - b.number);
  const groups = order.map((s) => ({ code: s.code, label: s.label, listings: listings.filter((l) => l.stall === s.code) }));
  const known = new Set(order.map((s) => s.code));
  const loose = listings.filter((l) => !known.has(l.stall));
  if (loose.length > 0) groups.push({ code: '?', label: 'Outros', listings: loose });
  return groups.filter((g) => g.listings.length > 0);
}
