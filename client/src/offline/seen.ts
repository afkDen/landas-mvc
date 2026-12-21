/**
 * Map data this device has already read, kept so the last map view opens without a signal. Files under a version folder
 * never change, so a second read costs no data. Holds at most MAX_READS answers; the oldest go first.
 */
import { neverChanges } from './rules';
import { parseRange } from './ranges';

export const MAX_READS = 600;
const MAX_BYTES = 4_000_000;

export type Seen = Pick<Cache, 'match' | 'put' | 'keys' | 'delete'>;

/** One address per read. The Cache API keeps no partial answers, so the range goes into the address. */
export function readKey(url: string, range: string | null): string {
  const plain = url.split('#')[0]!;
  return range ? `${plain}${plain.includes('?') ? '&' : '?'}range=${range.replace(/^bytes=/, '')}` : plain;
}

/** A partial answer, as a server would give it. */
export function partial(body: Blob, start: number): Response {
  return new Response(body, {
    status: 206,
    headers: {
      'Content-Type': 'application/octet-stream',
      'Content-Length': String(body.size),
      // The archive's size is not known here; "*" says so.
      'Content-Range': `bytes ${start}-${start + body.size - 1}/*`,
    },
  });
}

/**
 * True for a whole file, or for exactly the bytes that were asked for. The size of a part is what tells: another site's
 * Content-Range is not readable here.
 */
function complete(res: Response, size: number, range: string | null): boolean {
  return range ? res.status === 206 && size === parseRange(range)?.length : res.status === 200;
}

export async function readSeen(request: Request, dataPath: string, seen: Seen, ask: (r: Request) => Promise<Response> = fetch): Promise<Response> {
  const range = request.headers.get('Range');
  const key = readKey(request.url, range);
  const kept = async () => {
    const hit = await seen.match(key);
    return hit && range ? partial(await hit.blob(), parseRange(range)?.start ?? 0) : hit;
  };
  if (neverChanges(dataPath)) {
    const hit = await kept();
    if (hit) return hit;
  }
  let res: Response;
  try {
    res = await ask(request);
  } catch (error) {
    const hit = await kept();
    if (hit) return hit;
    throw error;
  }
  if (res.ok) {
    void res.clone().blob().then(async (body) => {
      if (body.size > MAX_BYTES || !complete(res, body.size, range)) return;
      await seen.put(key, new Response(body, { headers: { 'Content-Type': res.headers.get('Content-Type') ?? 'application/octet-stream' } }));
      const keys = await seen.keys();
      for (const old of keys.slice(0, Math.max(0, keys.length - MAX_READS))) await seen.delete(old);
    }).catch(() => undefined); // no room: the read is not kept
  }
  return res;
}
