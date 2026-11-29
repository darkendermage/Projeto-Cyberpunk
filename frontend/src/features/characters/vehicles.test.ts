import { describe, expect, it } from 'vitest';
import type { UpgradeChoice, VehicleChoice } from '../../api/characterTypes';
import { buyableVehicles, filterAcquire, filterVehicles, sdpTone, shopDaysLeft, sortUpgrades, vehicleStatus } from './vehicles';

const vehicle = (over: Partial<VehicleChoice>): VehicleChoice => ({
  itemId: 1, slug: 'x', name: 'Roadbike', classLabel: 'Bike', motoRank: 1, price: 20000, sdp: 35, move: 20, seats: 2, sp: null,
  canPick: true, reason: null, source: null, type: 'Motorcycle', stock: true, ...over,
});

const upgrade = (over: Partial<UpgradeChoice>): UpgradeChoice => ({
  itemId: 1, slug: 'x', name: 'NOS', motoRank: 1, buyPrice: 1000, techPrice: 1000, techDv: 24, moto: true, buy: true, tech: true,
  blocker: null, motoReason: null, count: 0, invented: false, freeWeapons: [], source: null, ...over,
});

describe('sdpTone', () => {
  it('goes from ok to bad as the SDP drops', () => {
    expect(sdpTone({ sdp: 50, sdpMax: 50 })).toBe('ok');
    expect(sdpTone({ sdp: 20, sdpMax: 50 })).toBe('warn');
    expect(sdpTone({ sdp: 0, sdpMax: 50 })).toBe('bad');
  });
});

describe('filterVehicles', () => {
  const list = [
    vehicle({ itemId: 1, name: 'Superbike', motoRank: 7, canPick: false }),
    vehicle({ itemId: 2, name: 'Roadbike', motoRank: 1 }),
    vehicle({ itemId: 3, name: 'JetBoy', motoRank: null }),
  ];

  it('puts what Moto can give now first and hides what it never gives', () => {
    expect(filterVehicles(list, '', true).map((v) => v.itemId)).toEqual([2, 1]);
  });

  it('keeps everything when buying and filters by name', () => {
    expect(filterVehicles(list, '', false)).toHaveLength(3);
    expect(filterVehicles(list, 'jet', false).map((v) => v.itemId)).toEqual([3]);
  });
});

describe('sortUpgrades', () => {
  it('lists the available ones before the blocked ones', () => {
    const sorted = sortUpgrades([upgrade({ itemId: 1, name: 'Armored', motoRank: 5, blocker: 'no' }), upgrade({ itemId: 2, motoRank: 5 }), upgrade({ itemId: 3, motoRank: 1 })], '');
    expect(sorted.map((u) => u.itemId)).toEqual([3, 2, 1]);
  });
});

describe('vehicleStatus', () => {
  const today = new Date(2026, 10, 24);
  it('puts destroyed and the Family shop before being out', () => {
    expect(vehicleStatus({ destroyed: true, inShopUntil: null, origin: 'Family', out: true }, today)).toBe('destroyed');
    expect(vehicleStatus({ destroyed: false, inShopUntil: '2026-11-30', origin: 'Family', out: false }, today)).toBe('shop');
    expect(vehicleStatus({ destroyed: false, inShopUntil: null, origin: 'Family', out: false }, today)).toBe('available');
    expect(vehicleStatus({ destroyed: false, inShopUntil: null, origin: 'Owned', out: true }, today)).toBe('owned');
  });
});

describe('filterAcquire', () => {
  it('keeps stock or named vehicles up to the Rank', () => {
    const list = [vehicle({ itemId: 1, motoRank: 1 }), vehicle({ itemId: 2, motoRank: 7 }), vehicle({ itemId: 3, stock: false, motoRank: 4 }), vehicle({ itemId: 4, stock: false, motoRank: null })];
    expect(filterAcquire(list, true, 4).map((v) => v.itemId)).toEqual([1]);
    expect(filterAcquire(list, false, 4).map((v) => v.itemId)).toEqual([3]);
    expect(filterAcquire(list, false, 99).map((v) => v.itemId)).toEqual([3, 4]);
  });
});

describe('buyableVehicles', () => {
  it('sorts by price and filters by name or class', () => {
    const list = [vehicle({ itemId: 1, price: 50000 }), vehicle({ itemId: 2, price: null, name: 'JetBoy' }), vehicle({ itemId: 3, price: 100, name: 'Bicycle', classLabel: 'Bicicleta' })];
    expect(buyableVehicles(list, '').map((v) => v.itemId)).toEqual([3, 1, 2]);
    expect(buyableVehicles(list, 'bici').map((v) => v.itemId)).toEqual([3]);
  });
});

describe('shopDaysLeft', () => {
  it('counts the days until the Family is done', () => {
    expect(shopDaysLeft('2026-11-30', new Date(2026, 10, 24))).toBe(6);
    expect(shopDaysLeft('2026-11-20', new Date(2026, 10, 24))).toBe(0);
    expect(shopDaysLeft(null)).toBe(0);
  });
});
