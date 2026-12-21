/**
 * Saved areas on this device, all in one cache that pages, the search and route workers and the service worker share:
 *
 *   /offline/areas/<id>                     the record: name, size, data version and where its parts are
 *   /offline/areas/<id>/<time>/<layer>-<n>  one block of a map archive
 *   the file's own address                  whole files: street graph, search and city data
 *
 * The record is written last, so a stopped download is never taken for a saved area.
 */
import type { BBox } from './archive-plan';
import type { ByteRange } from './ranges';

export const AREAS_CACHE = 'landas-areas';
/** Tells other tabs and the service worker that the saved areas changed. */
export const AREAS_CHANNEL = 'landas-areas';
const RECORDS = '/offline/areas/';

export interface SavedBlock extends ByteRange {
  /** Address of the block in the cache. */
  key: string;
}

export interface SavedArchive {
  /** Path of the archive under the data address. */
  path: string;
  blocks: SavedBlock[];
}

export interface SavedArea {
  id: string;
  name: string;
  bbox: BBox;
  bytes: number;
  dataVersion: number;
  /** The latest.json the area was saved from, so the same version is found again without a signal. */
  latest: unknown;
  archives: SavedArchive[];
  /** Addresses of the whole files. */
  files: string[];
  savedAt: number;
}

export const recordKey = (id: string) => RECORDS + encodeURIComponent(id);
export const blockKey = (id: string, savedAt: number, layer: string, n: number) => `${recordKey(id)}/${savedAt}/${layer}-${n}`;

/** Everything stored for an area, by address. */
export const partsOf = (area: SavedArea): string[] => [...area.archives.flatMap((a) => a.blocks.map((b) => b.key)), ...area.files];

/** What may be deleted with an area: its parts, except those another area still uses. */
export function partsToRemove(area: SavedArea, others: readonly SavedArea[]): string[] {
  const inUse = new Set(others.flatMap(partsOf));
  return partsOf(area).filter((part) => !inUse.has(part));
}

export interface AreaIndex {
  /** Blocks of every saved area by archive path, sorted by start. */
  blocks: Map<string, SavedBlock[]>;
  files: Set<string>;
  /** latest.json of the newest saved data. */
  latest: unknown;
}

/** Whether the area was saved from this data address. Another address has other files under the same paths. */
export const cameFrom = (area: SavedArea, root: string) => area.files.some((file) => file.startsWith(`${root}/`));

/** What the areas saved from one data address hold. */
export function indexOf(all: readonly SavedArea[], root: string): AreaIndex {
  const areas = all.filter((area) => cameFrom(area, root));
  const blocks = new Map<string, SavedBlock[]>();
  for (const { path, blocks: own } of areas.flatMap((a) => a.archives)) blocks.set(path, [...(blocks.get(path) ?? []), ...own]);
  for (const list of blocks.values()) list.sort((a, b) => a.start - b.start);
  const newest = areas.reduce<SavedArea | null>((best, a) => (!best || a.dataVersion > best.dataVersion ? a : best), null);
  return { blocks, files: new Set(areas.flatMap((a) => a.files)), latest: newest?.latest ?? null };
}

/** The saved areas, newest first. Empty when this browser keeps nothing. */
export async function listAreas(): Promise<SavedArea[]> {
  if (!('caches' in globalThis) || !(await caches.has(AREAS_CACHE))) return [];
  const cache = await caches.open(AREAS_CACHE);
  const records = (await cache.keys()).filter((request) => new RegExp(`^${RECORDS}[^/]+$`).test(new URL(request.url).pathname));
  const areas = await Promise.all(records.map(async (request) => (await (await cache.match(request))?.json()) as SavedArea));
  return areas.sort((a, b) => b.savedAt - a.savedAt);
}

export function announceAreas(): void {
  const channel = new BroadcastChannel(AREAS_CHANNEL);
  channel.postMessage(null);
  channel.close();
}

export async function removeArea(id: string): Promise<void> {
  const areas = await listAreas();
  const area = areas.find((a) => a.id === id);
  if (!area) return;
  const cache = await caches.open(AREAS_CACHE);
  await cache.delete(recordKey(id));
  announceAreas();
  await Promise.all(partsToRemove(area, areas.filter((a) => a.id !== id)).map((part) => cache.delete(part)));
}
