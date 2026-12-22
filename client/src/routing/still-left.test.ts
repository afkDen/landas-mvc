import { describe, expect, test } from 'vitest';
import { distE7, toE7 } from './geo';
import { stillLeftM } from './still-left';

const BASE = { lon: 120.98, lat: 14.58 };
// 0.000269 deg north is ~29.9 m (just below the 30 m cutoff); 0.000271 deg north is ~30.1 m (just above it)
const NEAR_M = distE7(toE7(BASE.lon), toE7(BASE.lat), toE7(BASE.lon), toE7(BASE.lat + 0.000269));
const FAR_M = distE7(toE7(BASE.lon), toE7(BASE.lat), toE7(BASE.lon), toE7(BASE.lat + 0.000271));

describe('stillLeftM', () => {
  test('returns 0 when route geometry is empty', () => {
    expect(stillLeftM({ geometry: [] }, BASE)).toBe(0);
  });

  test('returns 0 when the destination is just below 30 m from the route end', () => {
    expect(NEAR_M).toBeGreaterThan(29.5);
    expect(NEAR_M).toBeLessThan(30);
    expect(stillLeftM({ geometry: [[BASE.lon, BASE.lat]] }, { lon: BASE.lon, lat: BASE.lat + 0.000269 })).toBe(0);
  });

  test('returns the straight-line distance when the destination is just above 30 m from the route end', () => {
    expect(FAR_M).toBeGreaterThanOrEqual(30);
    expect(FAR_M).toBeLessThan(30.5);
    const route = { geometry: [[120.97, 14.57] as [number, number], [BASE.lon, BASE.lat] as [number, number]] };
    expect(stillLeftM(route, { lon: BASE.lon, lat: BASE.lat + 0.000271 })).toBeCloseTo(FAR_M, 6);
  });
});
