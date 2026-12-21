/**
 * Makes a smaller map archive from the tiles of a published one (PMTiles v3,
 * https://github.com/protomaps/PMTiles/blob/main/spec/v3/spec.md). `scripts/cut-map-data.mjs` uses it for the map that
 * travels with the app. The tiles stay byte for byte the same; only the header and the directories are new.
 */
import { bytesToHeader, type Entry } from 'pmtiles';
import type { TileAt } from './archive-plan';
import type { ByteRange } from './ranges';

const HEADER_BYTES = 127;
/** The reader takes the header and the root directory from the first 16 KiB. */
const ROOT_LIMIT = 16384 - HEADER_BYTES;
const LEAF_ENTRIES = 4096;

function varint(out: number[], value: number): void {
  let v = value;
  while (v >= 0x80) {
    out.push((v % 0x80) | 0x80);
    v = Math.floor(v / 0x80);
  }
  out.push(v);
}

export function serializeDirectory(entries: readonly Entry[]): Uint8Array {
  const out: number[] = [];
  varint(out, entries.length);
  entries.forEach((e, i) => varint(out, e.tileId - (entries[i - 1]?.tileId ?? 0)));
  for (const e of entries) varint(out, e.runLength);
  for (const e of entries) varint(out, e.length);
  entries.forEach((e, i) => {
    const before = entries[i - 1];
    varint(out, before && e.offset === before.offset + before.length ? 0 : e.offset + 1);
  });
  return new Uint8Array(out);
}

async function gzip(bytes: Uint8Array): Promise<Uint8Array> {
  const stream = new Blob([bytes as BlobPart]).stream().pipeThrough(new CompressionStream('gzip'));
  return new Uint8Array(await new Response(stream).arrayBuffer());
}

function join(parts: readonly Uint8Array[]): Uint8Array {
  const out = new Uint8Array(parts.reduce((sum, p) => sum + p.byteLength, 0));
  let at = 0;
  for (const p of parts) {
    out.set(p, at);
    at += p.byteLength;
  }
  return out;
}

export interface CutArchive {
  /** Everything before the tiles: header, directories and metadata. */
  front: Uint8Array;
  /** What to copy from the published archive after `front`, in this order. */
  copy: ByteRange[];
  bytes: number;
}

/** `head`: the start of the published archive. `metadata`: its metadata, as stored. */
export async function cutArchive(head: Uint8Array, metadata: Uint8Array, tiles: readonly TileAt[]): Promise<CutArchive> {
  const header = bytesToHeader(head.slice(0, HEADER_BYTES).buffer);
  const pack = header.internalCompression === 2 ? gzip : async (bytes: Uint8Array) => bytes;
  const wanted = [...new Map(tiles.map((t) => [t.id, t])).values()].sort((a, b) => a.id - b.id);
  // Equal tiles, such as open sea, are stored once. The order stays that of the published archive, so it is read once
  // from start to end.
  const copy = [...new Map(wanted.map(({ start, length }) => [start, { start, length }])).values()].sort((a, b) => a.start - b.start);
  const placed = new Map<number, number>();
  let dataBytes = 0;
  for (const { start, length } of copy) {
    placed.set(start, dataBytes);
    dataBytes += length;
  }
  const entries: Entry[] = [];
  for (const { id, start, length } of wanted) {
    const offset = placed.get(start)!;
    const last = entries.at(-1);
    if (last && last.offset === offset && last.tileId + last.runLength === id) last.runLength++;
    else entries.push({ tileId: id, offset, length, runLength: 1 });
  }

  let root = await pack(serializeDirectory(entries));
  const leaves: Uint8Array[] = [];
  if (root.byteLength > ROOT_LIMIT) {
    const pointers: Entry[] = [];
    let offset = 0;
    for (let i = 0; i < entries.length; i += LEAF_ENTRIES) {
      const leaf = await pack(serializeDirectory(entries.slice(i, i + LEAF_ENTRIES)));
      pointers.push({ tileId: entries[i]!.tileId, offset, length: leaf.byteLength, runLength: 0 });
      leaves.push(leaf);
      offset += leaf.byteLength;
    }
    root = await pack(serializeDirectory(pointers));
    if (root.byteLength > ROOT_LIMIT) throw new Error('too many tiles for one level of directories');
  }

  const leaf = join(leaves);
  const first = head.slice(0, HEADER_BYTES);
  const view = new DataView(first.buffer);
  const metadataAt = HEADER_BYTES + root.byteLength;
  const leafAt = metadataAt + metadata.byteLength;
  const dataAt = leafAt + leaf.byteLength;
  // Offsets and lengths of the four sections, then how many tiles, entries and different tiles there are.
  const numbers = [HEADER_BYTES, root.byteLength, metadataAt, metadata.byteLength, leafAt, leaf.byteLength, dataAt, dataBytes, wanted.length, entries.length, copy.length];
  numbers.forEach((n, i) => view.setBigUint64(8 + i * 8, BigInt(n), true));
  first[96] = 0; // a shared tile may lie before tiles with a lower id
  const front = join([first, root, metadata, leaf]);
  return { front, copy, bytes: front.byteLength + dataBytes };
}
