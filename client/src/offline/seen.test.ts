import { beforeEach, expect, test, vi } from 'vitest';
import { MAX_READS, readKey, readSeen, type Seen } from './seen';

let kept: Map<string, Response>;
const seen = {
  match: async (key: RequestInfo | URL) => kept.get(String(key))?.clone(),
  put: async (key: RequestInfo | URL, res: Response) => void kept.set(String(key), res),
  keys: async () => [...kept.keys()] as unknown as Request[],
  delete: async (key: RequestInfo | URL) => kept.delete(String(key)),
} as Seen;
beforeEach(() => { kept = new Map(); });

const url = 'https://data.test/data/v1/a.bin';
const path = 'data/v1/a.bin';
const noSignal = async () => { throw new TypeError('Failed to fetch'); };
const ranged = () => new Request(url, { headers: { Range: 'bytes=10-13' } });
const partial = async () => new Response('abcd', { status: 206 });

test('a part of a file is read once and then answered as the same part', async () => {
  await readSeen(ranged(), path, seen, partial);
  await vi.waitFor(() => expect(kept.has(readKey(url, 'bytes=10-13'))).toBe(true));
  const again = await readSeen(ranged(), path, seen, noSignal);
  expect(again.status).toBe(206);
  expect(again.headers.get('Content-Range')).toBe('bytes 10-13/*');
  expect(await again.text()).toBe('abcd');
});

test('files that change are asked for again, and the copy answers without a signal', async () => {
  const latest = new Request('https://data.test/latest.json');
  await readSeen(latest, 'latest.json', seen, async () => new Response('1'));
  await vi.waitFor(() => expect(kept.size).toBe(1));
  expect(await (await readSeen(latest, 'latest.json', seen, async () => new Response('2'))).text()).toBe('2');
  expect(await (await readSeen(latest, 'latest.json', seen, noSignal)).text()).toMatch(/[12]/);
});

test('errors and wrong parts are not kept', async () => {
  await readSeen(new Request(url), path, seen, async () => new Response(null, { status: 404 }));
  await readSeen(ranged(), path, seen, async () => new Response('whole file'));
  await readSeen(ranged(), path, seen, async () => new Response('ab', { status: 206 }));
  await new Promise((done) => setTimeout(done, 5));
  expect(kept.size).toBe(0);
  await expect(readSeen(new Request(url), path, seen, noSignal)).rejects.toThrow();
});

test('the oldest reads go first', async () => {
  for (let i = 0; i < MAX_READS; i++) kept.set(`old-${i}`, new Response());
  await readSeen(new Request(url), path, seen, async () => new Response('new'));
  await vi.waitFor(() => expect(kept.has('old-0')).toBe(false));
  expect(kept.size).toBe(MAX_READS);
  expect(kept.has(url)).toBe(true);
});
