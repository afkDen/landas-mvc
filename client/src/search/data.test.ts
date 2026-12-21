import { afterEach, expect, test, vi } from 'vitest';
import { DataUnavailableError, decodeJson, readDataFile } from './data';

const BASE = 'https://data.test/v1';
const bytes = (s: string) => new TextEncoder().encode(s);
afterEach(() => vi.unstubAllGlobals());

test('says whether a file came from a saved area', async () => {
  vi.stubGlobal('fetch', async (url: string) => new Response(url, { headers: url.endsWith('b.gz') ? { 'X-Saved-Area': '1' } : {} }));
  expect(await readDataFile('search/a.gz', BASE)).toEqual({ bytes: bytes(`${BASE}/search/a.gz`), from: 'network' });
  expect((await readDataFile('search/b.gz', BASE)).from).toBe('device');
});

test('tells no signal from a missing file', async () => {
  vi.stubGlobal('fetch', async () => { throw new TypeError('Failed to fetch'); });
  await expect(readDataFile('a', BASE)).rejects.toMatchObject({ offline: true });
  vi.stubGlobal('fetch', async () => new Response(null, { status: 404 }));
  const missing = await readDataFile('a', BASE).catch((e: unknown) => e);
  expect(missing).toBeInstanceOf(DataUnavailableError);
  expect(missing).toMatchObject({ offline: false });
});

test('decodeJson reads gzip bodies and plain JSON', async () => {
  const gz = new Uint8Array(await new Response(new Blob([bytes('{"a":1}')]).stream().pipeThrough(new CompressionStream('gzip'))).arrayBuffer());
  expect(await decodeJson(gz)).toEqual({ a: 1 });
  expect(await decodeJson(bytes('{"b":2}'))).toEqual({ b: 2 });
});
