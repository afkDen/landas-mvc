import { expect, test } from 'vitest';
import { blockKey, indexOf, partsToRemove, type SavedArea } from './areas';
import { graphTiles, searchFiles } from './save-area';

const area = (id: string, over: Partial<SavedArea> = {}): SavedArea => ({
  id, name: id, bbox: [121, 14.5, 121.1, 14.6], bytes: 10, dataVersion: 1, latest: { v: 1 }, savedAt: 1,
  archives: [{ path: 'data/v1/basemap.pmtiles.gz', blocks: [{ key: blockKey(id, 1, 'basemap', 0), start: 0, length: 10 }] }],
  files: ['https://data.test/shared.gz', `https://data.test/${id}.bin`],
  ...over,
});

test('removing an area leaves the files another area still uses', () => {
  expect(partsToRemove(area('pateros'), [area('pasig')])).toEqual(['/offline/areas/pateros/1/basemap-0', 'https://data.test/pateros.bin']);
  expect(partsToRemove(area('pateros'), [])).toContain('https://data.test/shared.gz');
});

test('the index joins every area and names the newest data', () => {
  const later = area('pasig', { dataVersion: 2, latest: { v: 2 } });
  later.archives = [{ path: 'data/v1/basemap.pmtiles.gz', blocks: [{ key: 'b', start: -5, length: 2 }] }];
  const index = indexOf([area('pateros'), later], 'https://data.test');
  expect(index.latest).toEqual({ v: 2 });
  expect(index.blocks.get('data/v1/basemap.pmtiles.gz')!.map((block) => block.start)).toEqual([-5, 0]);
  expect(index.files.size).toBe(3);
  expect(indexOf([], 'https://data.test').latest).toBeNull();
  expect(indexOf([later], 'http://localhost/map-data').blocks.size, 'saved from another address').toBe(0);
});

test('the street graph comes with a margin around the area, search files without', () => {
  // Column 13701 of zoom 14 is 121.047 to 121.069 east; row 7522 is 14.541 to 14.562 north.
  const tiles = [[14, 13701, 7522, 5], [14, 13702, 7522, 6], [14, 13705, 7522, 7]];
  const inside: [number, number, number, number] = [121.05, 14.545, 121.06, 14.555];
  expect(graphTiles({ columns: ['z', 'x', 'y', 'bytes'], tiles }, inside)).toEqual([{ path: 'graph/14/13701/7522.bin', bytes: 5 }, { path: 'graph/14/13702/7522.bin', bytes: 6 }]);
  expect(searchFiles(tiles as [number, number, number, number][], inside)).toEqual([{ path: 'search/14-13701-7522.json.gz', bytes: 5 }]);
});
