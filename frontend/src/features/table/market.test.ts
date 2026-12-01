import { describe, expect, it } from 'vitest';
import type { PlayerMarketListing } from '../../api/tableTypes';
import { groupByStall, matchesListing } from './market';

const item = (id: number, stall: string, name: string, manufacturer: string | null = null): PlayerMarketListing => ({
  id, stall, itemId: id, name, categoryKey: 'weapons', manufacturer, description: null, book: null, page: null,
  price: 100, priceCategory: 'Costly', quality: null, condition: 'Normal', stock: null,
});

describe('table market', () => {
  it('searches name and manufacturer ignoring accents and case', () => {
    expect(matchesListing(item(1, 'A', 'Pistola Média'), 'media')).toBe(true);
    expect(matchesListing(item(1, 'A', 'Rifle', 'Militech'), 'MILI')).toBe(true);
    expect(matchesListing(item(1, 'A', 'Rifle'), 'faca')).toBe(false);
    expect(matchesListing(item(1, 'A', 'Rifle'), '  ')).toBe(true);
  });

  it('groups by stall in stall order and drops empty stalls', () => {
    const stalls = [{ code: 'B', number: 2, label: 'Booth 2', listings: 1 }, { code: 'A', number: 1, label: 'Booth 1', listings: 1 }, { code: 'C', number: 3, label: 'Booth 3', listings: 0 }];
    const groups = groupByStall({ stalls }, [item(1, 'B', 'x'), item(2, 'A', 'y'), item(3, 'Z', 'z')]);
    expect(groups.map((g) => g.code)).toEqual(['A', 'B', '?']);
    expect(groups[2].listings[0].id).toBe(3);
  });
});
