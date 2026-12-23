import { fileURLToPath } from 'node:url';
import { gunzipSync } from 'node:zlib';
import { describe, expect, test, vi } from 'vitest';
import { FileTileSource } from './testing/file-source';
import { findTile, parseTileIndex, TileStore, tileOf } from './tiles';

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

const cebu = fileURLToPath(new URL('../../tests/fixtures/routing/cebu', import.meta.url));
const north = '12/3457/1929';
const south = '12/3457/1930';

describe('graph tile loading', () => {
  test('retries a failed index download and shares the successful result across lookups', async () => {
    const source = new FileTileSource(cebu);
    const read = vi.spyOn(source, 'index').mockRejectedValueOnce(new Error('offline'));
    const store = new TileStore(source);

    await expect(store.has(north)).rejects.toThrow('offline');
    const lookups = await Promise.all([store.has(north), store.tileKeyAt(123.9, 10.3)]);
    expect(lookups).toEqual([true, south]);
    expect(await store.has(south)).toBe(true);
    expect(read).toHaveBeenCalledTimes(2);
  });

  test('does not cache an index that failed to parse', async () => {
    const source = new FileTileSource(cebu);
    vi.spyOn(source, 'index').mockResolvedValueOnce({});
    const store = new TileStore(source);
    await expect(store.index()).rejects.toThrow(/tile index/);
    expect(await store.has(north)).toBe(true);
  });

  test('shares one download and one decoded tile between simultaneous requests', async () => {
    const source = new FileTileSource(cebu);
    const read = vi.spyOn(source, 'tile');
    const store = new TileStore(source);
    const [first, second] = await Promise.all([store.get(north), store.get(north)]);

    expect(second).toBe(first);
    expect(await store.get(north)).toBe(first);
    expect(read).toHaveBeenCalledTimes(1);
    expect(store.stats.fetched).toBe(1);
  });

  test('also loads a tile when the server already removed the gzip layer', async () => {
    const source = new FileTileSource(cebu);
    const body = gunzipSync(await source.tile(12, 3457, 1929));
    vi.spyOn(source, 'tile').mockResolvedValueOnce(body);
    const { g } = await new TileStore(source).get(north);
    expect([g.z, g.x, g.y]).toEqual([12, 3457, 1929]);
    expect(g.edgeFrom).toHaveLength(1);
  });

  test('leaves a failed tile out of the cache so the next request can retry', async () => {
    const source = new FileTileSource(cebu);
    const read = vi.spyOn(source, 'tile').mockRejectedValueOnce(new Error('offline'));
    const store = new TileStore(source);
    await expect(store.get(south)).rejects.toThrow('offline');
    expect(store.size).toBe(0);
    expect((await store.get(south)).key).toBe(south);
    expect(read).toHaveBeenCalledTimes(2);
  });
});

describe('graph tile eviction', () => {
  test('keeps both sides of a crossing available until the search releases them', async () => {
    const store = new TileStore(new FileTileSource(cebu), 1);
    const first = await store.get(north);
    const second = await store.get(south);
    expect(store.bySlotId(first.slot)).toBe(first);
    expect(store.bySlotId(second.slot)).toBe(second);

    store.unpinAll();
    expect(store.size).toBe(1);
    expect(store.peek(north)).toBeUndefined();
    expect(() => store.bySlotId(first.slot)).toThrow(/not loaded/);
    expect(store.peek(south)).toBe(second);
  });

  test('keeps the most recently used tile even when it was loaded first', async () => {
    const store = new TileStore(new FileTileSource(cebu), 1);
    const first = await store.get(north);
    await store.get(south);
    await store.get(north);
    store.unpinAll();

    expect(store.peek(north)).toBe(first);
    expect(store.peek(south)).toBeUndefined();
  });

  test('pins a cached slot again when a later search uses it', async () => {
    const store = new TileStore(new FileTileSource(cebu), 1);
    const first = await store.get(north);
    store.unpinAll();

    expect(store.peek(first.slot)).toBe(first);
    await store.get(south);
    expect(store.bySlotId(first.slot)).toBe(first);
    store.unpinAll();
    expect(store.peek(first.slot)).toBeUndefined();
  });
});
