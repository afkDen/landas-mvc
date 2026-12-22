import { describe, expect, test } from 'vitest';
import { M_PER_E7, cutPolyline, distE7, projectOnPolyline, reversePolyline, toE7 } from './geo';

// Ermita, Manila reference point (~14.58 N, 120.98 E)
const LAT = toE7(14.58);
const LON = toE7(120.98);
const DEG_001 = 10_000; // 0.001 degrees in 1e-7 units

describe('toE7 and distE7', () => {
  test('rounds degrees to 1e-7 integer units', () => {
    expect(toE7(14.58000004)).toBe(145800000);
    expect(toE7(14.58000006)).toBe(145800001);
    expect(toE7(-120.98)).toBe(-1209800000);
  });

  test('returns zero for identical points and is symmetric', () => {
    expect(distE7(LON, LAT, LON, LAT)).toBe(0);
    expect(distE7(LON, LAT, LON + 500, LAT + 1200)).toBeCloseTo(distE7(LON + 500, LAT + 1200, LON, LAT), 9);
  });

  test('matches spherical latitude distance and shrinks longitude by cos(lat)', () => {
    const north = distE7(LON, LAT, LON, LAT + DEG_001);
    const east = distE7(LON, LAT, LON + DEG_001, LAT);
    const expectedNorth = DEG_001 * M_PER_E7;
    expect(north).toBeCloseTo(expectedNorth, 6);
    expect(east).toBeCloseTo(expectedNorth * Math.cos((14.58 * Math.PI) / 180), 4);
    expect(east).toBeLessThan(north);
  });
});

describe('projectOnPolyline', () => {
  const eastLine = [LON, LAT, LON + 1000, LAT];

  test('projects perpendicularly onto the interior of a segment', () => {
    const pr = projectOnPolyline(LON + 500, LAT + 200, eastLine);
    expect(pr.x).toBe(LON + 500);
    expect(pr.y).toBe(LAT);
    expect(pr.dist).toBeCloseTo(200 * M_PER_E7, 3);
    expect(pr.along).toBeCloseTo(pr.total / 2, 3);
  });

  test('clamps projections before the start and past the end', () => {
    const before = projectOnPolyline(LON - 300, LAT, eastLine);
    expect(before.x).toBe(LON);
    expect(before.y).toBe(LAT);
    expect(before.along).toBe(0);
    expect(before.dist).toBeCloseTo(distE7(LON - 300, LAT, LON, LAT), 6);

    const after = projectOnPolyline(LON + 1300, LAT, eastLine);
    expect(after.x).toBe(LON + 1000);
    expect(after.y).toBe(LAT);
    expect(after.along).toBeCloseTo(after.total, 6);
    expect(after.dist).toBeCloseTo(distE7(LON + 1300, LAT, LON + 1000, LAT), 6);
  });

  test('chooses the nearest segment and accumulates along and total distance', () => {
    // East 0.0001 deg, then north 0.0001 deg
    const corner = [LON, LAT, LON + 1000, LAT, LON + 1000, LAT + 1000];
    const seg1 = distE7(LON, LAT, LON + 1000, LAT);
    const seg2 = distE7(LON + 1000, LAT, LON + 1000, LAT + 1000);

    const pr = projectOnPolyline(LON + 1100, LAT + 500, corner);
    expect(pr.x).toBe(LON + 1000);
    expect(pr.y).toBe(LAT + 500);
    expect(pr.along).toBeCloseTo(seg1 + seg2 / 2, 2);
    expect(pr.total).toBeCloseTo(seg1 + seg2, 2);
  });

  test('handles a zero-length segment without NaN', () => {
    const pr = projectOnPolyline(LON + 100, LAT, [LON, LAT, LON, LAT]);
    expect(Number.isFinite(pr.dist)).toBe(true);
    expect(pr.x).toBe(LON);
    expect(pr.y).toBe(LAT);
    expect(pr.along).toBe(0);
    expect(pr.total).toBe(0);
  });

  test('handles empty and single-point polylines without throwing', () => {
    expect(projectOnPolyline(LON, LAT, [])).toMatchObject({ dist: Infinity, total: 0 });
    expect(projectOnPolyline(LON, LAT, [LON, LAT])).toMatchObject({ dist: Infinity, total: 0 });
  });
});

describe('cutPolyline', () => {
  const line = [LON, LAT, LON + 1000, LAT, LON + 1000, LAT + 1000];
  const seg1 = distE7(LON, LAT, LON + 1000, LAT);
  const seg2 = distE7(LON + 1000, LAT, LON + 1000, LAT + 1000);

  test('slices across a corner between interior distances', () => {
    const cut = cutPolyline(line, seg1 / 2, seg1 + seg2 / 2);
    expect(cut).toEqual([
      LON + 500, LAT,
      LON + 1000, LAT,
      LON + 1000, LAT + 500,
    ]);
  });

  test('clamps cuts beyond the start and end of the polyline', () => {
    const cut = cutPolyline(line, -50, seg1 + seg2 + 500);
    expect(cut).toEqual(line);
  });

  test('skips zero-length segments and avoids duplicate consecutive vertices', () => {
    const withDup = [LON, LAT, LON, LAT, LON + 1000, LAT];
    const cut = cutPolyline(withDup, 0, seg1);
    expect(cut).toEqual([LON, LAT, LON + 1000, LAT]);
  });

  test('returns a single point when start and end distance match', () => {
    expect(cutPolyline(line, seg1 / 2, seg1 / 2)).toEqual([LON + 500, LAT]);
  });
});

describe('reversePolyline', () => {
  test('reverses coordinate pairs without mutating the input', () => {
    const orig = [1, 2, 3, 4, 5, 6];
    const rev = reversePolyline(orig);
    expect(rev).toEqual([5, 6, 3, 4, 1, 2]);
    expect(orig).toEqual([1, 2, 3, 4, 5, 6]);
    expect(reversePolyline(rev)).toEqual(orig);
  });

  test('handles empty and single-point polylines', () => {
    expect(reversePolyline([])).toEqual([]);
    expect(reversePolyline([10, 20])).toEqual([10, 20]);
  });
});
