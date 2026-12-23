import { describe, expect, test } from 'vitest';
import { findTile, parseTileIndex, tileOf } from './tiles';

describe('graph tile lookup', () => {
  test('reads a base tile without treating its byte and feature counts as part of the key', () => {
    const index = parseTileIndex({
      format: 'landas-graph', extract_date: '2026-12-12', tiles: [[12, 3457, 1929, 199, 1, 2]],
    });
    expect(index.extractDate).toBe('2026-12-12');
    expect(findTile(index, 123.9, 10.33)).toBe('12/3457/1929');
    expect(findTile(index, 123.9, 10.3)).toBeNull();
  });

  test('follows split tiles down to the listed child and leaves an empty sibling uncovered', () => {
    const index = parseTileIndex({
      format: 'landas-graph', base_zoom: 12, max_zoom: 14,
      tiles: [[13, 6849, 3760], [14, 13697, 7521]],
    });
    expect(findTile(index, 120.99, 14.58)).toBe('13/6849/3760');
    expect(findTile(index, 120.98, 14.58)).toBe('14/13697/7521');
    expect(findTile(index, 120.98, 14.6)).toBeNull();
  });

  test('keeps the poles and the antimeridian inside the tile grid', () => {
    expect(tileOf(-180, 90, 12)).toEqual([0, 0]);
    expect(tileOf(180, -90, 12)).toEqual([4095, 4095]);
  });

  test('rejects an unrelated index or a missing tile list', () => {
    expect(() => parseTileIndex({ format: 'other', tiles: [] })).toThrow(/tile index/);
    expect(() => parseTileIndex({ format: 'landas-graph' })).toThrow(/tile index/);
  });
});
