import { describe, expect, test } from 'vitest';
import { readSpot, spotInHash } from './part';
import { box, edgesCross, problemWith, readArea, squareKm, writeArea, type Corner } from './shape';

const square: Corner[] = [[120.98, 14.58], [120.99, 14.58], [120.99, 14.59], [120.98, 14.59]];
const bowTie: Corner[] = [[120.98, 14.58], [120.99, 14.59], [120.99, 14.58], [120.98, 14.59]];

describe('a spot', () => {
  test('is read from typed numbers and from a link', () => {
    expect(readSpot(' 14.5826 ', '120.9787')).toEqual({ lat: 14.5826, lon: 120.9787 });
    expect(spotInHash('#lat=14.5826&lng=120.9787&what=Curb')).toEqual({ lat: 14.5826, lon: 120.9787 });
  });

  test.each([['', ''], ['14.58', ''], ['abc', '120.97'], ['120.97', '14.58'], ['0', '0']])('refuses %s, %s', (lat, lng) => {
    expect(readSpot(lat, lng)).toBeNull();
  });
});

describe('an area', () => {
  test('keeps its corners through GeoJSON, closed and against the clock', () => {
    const clockwise = [...square].reverse();
    const saved = JSON.parse(writeArea(clockwise)) as { coordinates: Corner[][] };
    expect(saved.coordinates[0]).toHaveLength(5);
    expect(saved.coordinates[0]![0]).toEqual(saved.coordinates[0]![4]);
    expect(readArea(writeArea(clockwise))).toEqual(square);
  });

  test('is not read from damaged text, a shape with holes or a place abroad', () => {
    expect(readArea('{oops')).toBeNull();
    expect(readArea(JSON.stringify({ type: 'MultiPolygon', coordinates: [] }))).toBeNull();
    expect(readArea(JSON.stringify({ type: 'Polygon', coordinates: [[[0, 0], [1, 0], [1, 1], [0, 0]]] }))).toBeNull();
  });

  test('can be saved only with enough corners, no crossing edges and a fair size', () => {
    expect(problemWith(square.slice(0, 2), 10)).toBe('few');
    expect(edgesCross(square)).toBe(false);
    expect(problemWith(bowTie, 10)).toBe('crossed');
    expect(edgesCross(bowTie)).toBe(true);
    expect(problemWith(square, 1)).toBe('large');
    expect(problemWith(square, 10)).toBeNull();
    expect(squareKm(square)).toBeCloseTo(1.19, 1);
  });

  test('can be typed as four edges', () => {
    expect(box(14.59, 14.58, 120.99, 120.98)).toEqual(square);
    expect(box(14.58, 14.59, 120.99, 120.98)).toBeNull();
    expect(box(Number.NaN, 14.58, 120.99, 120.98)).toBeNull();
  });
});
