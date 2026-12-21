/**
 * Saving an area: first what it holds and how big it is, then the download.
 *
 *   map        the parts of the three national archives that draw the area
 *   directions the street graph around it
 *   search     the list of cities and barangays, and the places in the area
 *   checks     how well streets are checked, city outlines, rest stops and transit stops
 */
import { archiveRangeReader } from '../map/archives';
import { outlinesUrl } from '../map/coverage';
import { resolveDataSource, type DataSource } from '../map/data-source';
import { decodeJson } from '../search/data';
import { AREAS_CACHE, announceAreas, blockKey, listAreas, partsOf, partsToRemove, recordKey, type SavedArchive, type SavedArea } from './areas';
import { planArchive, type BBox, type RangeReader } from './archive-plan';
import type { ByteRange } from './ranges';

export interface AreaChoice {
  id: string;
  name: string;
  bbox: BBox;
}

interface PlannedFile {
  url: string;
  bytes: number;
  /** Already read while planning. */
  body?: Uint8Array;
}

export interface AreaPlan {
  choice: AreaChoice;
  source: DataSource;
  archives: { layer: string; url: string; blocks: ByteRange[] }[];
  files: PlannedFile[];
  bytes: number;
}

export class NoSpaceError extends Error {}

/** Metro Manila, the largest named area, is about 75 MB. */
const MAX_BYTES = 400e6;
/**
 * Streets within about 2 km of the area come along: a route inside it can bend outside, and someone who strays still
 * gets a new way back.
 */
const GRAPH_MARGIN = 0.02;

function tileBox(z: number, x: number, y: number): BBox {
  const n = 2 ** z;
  const lat = (row: number) => (Math.atan(Math.sinh(Math.PI * (1 - (2 * row) / n))) * 180) / Math.PI;
  return [(x / n) * 360 - 180, lat(y + 1), ((x + 1) / n) * 360 - 180, lat(y)];
}
const meets = (a: BBox, b: BBox) => a[0] <= b[2] && a[2] >= b[0] && a[1] <= b[3] && a[3] >= b[1];

/** The graph tiles around the area. `columns` names the numbers of each row in graph/tiles.json. */
export function graphTiles(index: { columns: string[]; tiles: number[][] }, bbox: BBox): { path: string; bytes: number }[] {
  const at = (name: string) => index.columns.indexOf(name);
  const [z, x, y, bytes] = [at('z'), at('x'), at('y'), at('bytes')];
  const box: BBox = [bbox[0] - GRAPH_MARGIN, bbox[1] - GRAPH_MARGIN, bbox[2] + GRAPH_MARGIN, bbox[3] + GRAPH_MARGIN];
  return index.tiles
    .filter((t) => meets(tileBox(t[z]!, t[x]!, t[y]!), box))
    .map((t) => ({ path: `graph/${t[z]}/${t[x]}/${t[y]}.bin`, bytes: t[bytes]! }));
}

/** The search files whose square meets the area. */
export function searchFiles(shards: [number, number, number, number, ...unknown[]][], bbox: BBox): { path: string; bytes: number }[] {
  return shards.filter(([z, x, y]) => meets(tileBox(z, x, y), bbox)).map(([z, x, y, bytes]) => ({ path: `search/${z}-${x}-${y}.json.gz`, bytes }));
}

/** Past the service worker, so a download is not also kept among the reads this device has seen. */
const download = (url: string, init?: RequestInit) => fetch(url, { ...init, cache: 'no-store' });

function rangeReader(url: string): RangeReader {
  const split = archiveRangeReader(url, download);
  if (split) return split;
  return async (start, length, signal) => {
    const res = await download(url, { headers: { Range: `bytes=${start}-${start + length - 1}` }, signal });
    if (res.status !== 206) throw new Error(`range read failed (${res.status})`);
    return new Uint8Array(await res.arrayBuffer());
  };
}

async function whole(url: string, signal?: AbortSignal): Promise<Uint8Array> {
  const res = await download(url, { signal });
  if (!res.ok) throw new Error(`${url} answered ${res.status}`);
  return new Uint8Array(await res.arrayBuffer());
}

/** What saving this area takes. Reads only lists and directories, so the size is known before the big download. */
export async function planArea(choice: AreaChoice, signal?: AbortSignal): Promise<AreaPlan> {
  const source = await resolveDataSource();
  if (!source.latest) throw new Error('no map data');
  const at = (path: string) => `${source.folder}/${path}`;
  const read = async (url: string): Promise<PlannedFile & { body: Uint8Array }> => {
    const body = await whole(url, signal);
    return { url, bytes: body.byteLength, body };
  };
  const [archives, graph, gazetteer, ...others] = await Promise.all([
    Promise.all((['basemap', 'pedestrian', 'flood'] as const).map(async (layer) => {
      const url = source.archives[layer];
      const plan = await planArchive(rangeReader(url), choice.bbox, { signal, maxBytes: MAX_BYTES });
      return { layer, url, blocks: plan.blocks, bytes: plan.bytes };
    })),
    read(at('graph/tiles.json')),
    read(at('search/gazetteer.json.gz')),
    read(source.archives.coverage),
    read(outlinesUrl(source.archives.coverage)),
    read(at('places/stops.json')),
  ]);
  const tiles = graphTiles(await decodeJson(graph.body), choice.bbox);
  const { shards } = await decodeJson<{ shards: Parameters<typeof searchFiles>[0] }>(gazetteer.body);
  const files: PlannedFile[] = [graph, gazetteer, ...others, ...[...tiles, ...searchFiles(shards, choice.bbox)].map(({ path, bytes }) => ({ url: at(path), bytes }))];
  const bytes = [...archives, ...files].reduce((sum, part) => sum + part.bytes, 0);
  return { choice, source, archives, files, bytes };
}

async function hasRoom(bytes: number): Promise<boolean> {
  const { quota, usage } = (await navigator.storage?.estimate?.().catch(() => undefined)) ?? {};
  return quota === undefined || usage === undefined || quota - usage > bytes * 1.1;
}

/** Runs the jobs, a few at a time. The first failure stops the rest. */
async function inTurns(jobs: (() => Promise<void>)[], atOnce = 4): Promise<void> {
  let next = 0;
  let failed = false;
  const run = async () => {
    while (!failed && next < jobs.length) {
      try {
        await jobs[next++]!();
      } catch (error) {
        failed = true;
        throw error;
      }
    }
  };
  await Promise.all(Array.from({ length: atOnce }, run));
}

/** Downloads a planned area. Leaves nothing behind when it is stopped or fails. */
export async function saveArea(plan: AreaPlan, onProgress: (done: number) => void, signal?: AbortSignal): Promise<SavedArea> {
  if (!(await hasRoom(plan.bytes))) throw new NoSpaceError();
  // Asks the browser to keep the areas when the device runs low on space.
  void navigator.storage?.persist?.().catch(() => false);
  const cache = await caches.open(AREAS_CACHE);
  const before = await listAreas();
  const already = new Set(before.flatMap(partsOf));
  const savedAt = Date.now();
  const { choice, source } = plan;
  let done = 0;
  const tick = (bytes: number) => onProgress((done += bytes));
  const area: SavedArea = {
    ...choice, bytes: plan.bytes, dataVersion: source.dataVersion ?? 0, latest: source.latest, savedAt,
    archives: plan.archives.map(({ layer, url, blocks }): SavedArchive => ({
      path: url.slice(source.root.length + 1),
      blocks: blocks.map((block, n) => ({ ...block, key: blockKey(choice.id, savedAt, layer, n) })),
    })),
    files: plan.files.map((file) => file.url),
  };
  const put = (key: string, body: Uint8Array) => cache.put(key, new Response(body as BodyInit));
  try {
    await inTurns([
      ...area.archives.flatMap(({ path, blocks }) => blocks.map((block) => async () => {
        const body = await rangeReader(`${source.root}/${path}`)(block.start, block.length, signal);
        if (body.byteLength !== block.length) throw new Error('short read');
        await put(block.key, body);
        tick(block.length);
      })),
      ...plan.files.map((file) => async () => {
        signal?.throwIfAborted();
        if (!already.has(file.url)) await put(file.url, file.body ?? (await whole(file.url, signal)));
        tick(file.bytes);
      }),
    ]);
    signal?.throwIfAborted();
    await cache.put(recordKey(area.id), Response.json(area));
  } catch (error) {
    await Promise.all(partsToRemove(area, before).map((part) => cache.delete(part)));
    throw (error as Error).name === 'QuotaExceededError' ? new NoSpaceError() : error;
  }
  const previous = before.find((a) => a.id === area.id);
  const kept = [area, ...before.filter((a) => a.id !== area.id)];
  if (previous) await Promise.all(partsToRemove(previous, kept).map((part) => cache.delete(part)));
  announceAreas();
  return area;
}
