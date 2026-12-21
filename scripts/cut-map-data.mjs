// Makes a small copy of the published map data for a few areas, so the app runs without internet.
//   node scripts/cut-map-data.mjs [--areas metro-manila,cebu-city] [--out map-data] [--from <data address>]
//                                 [--country-zoom 10] [--max-mb 200] [--dry-run]
//
// Needs the packages of client/ (npm ci in that folder). Area names are the ids in the published packs/index.json.
// It reads only the parts it needs, never a whole archive. The result has the layout of the published site:
//   map-data/latest.json, ATTRIBUTION.txt
//   map-data/data/v{n}/  the three archives in parts, graph/, search/, places/, coverage files, packs/, manifest.json
// {n} is the time of the cut: the files of a folder never change, so browsers may keep them.
import { createHash } from 'node:crypto';
import { existsSync } from 'node:fs';
import { mkdir, open, rename, rm, writeFile } from 'node:fs/promises';
import { createRequire } from 'node:module';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { parseArgs } from 'node:util';
import { gunzipSync, gzipSync } from 'node:zlib';

const client = fileURLToPath(new URL('../client/', import.meta.url));
const { values: options } = parseArgs({
  options: {
    areas: { type: 'string', default: 'metro-manila,cebu-city' },
    out: { type: 'string', default: 'map-data' },
    from: { type: 'string', default: 'https://afkden.github.io/landas-mvc' },
    'country-zoom': { type: 'string', default: '10' },
    'max-mb': { type: 'string', default: '200' },
    'dry-run': { type: 'boolean', default: false },
  },
});
const PART_BYTES = 8 * 1024 * 1024;
/** The map goes on a little past an area's box, as far as a route may bend outside it (about 2 km). */
const MARGIN = 0.02;
const AT_ONCE = 6;
const LAYERS = ['basemap', 'pedestrian', 'flood'];

// The app's own code picks the tiles, so a cut area holds what a downloaded area holds.
const { runnerImport } = await import(pathToFileURL(createRequire(join(client, 'package.json')).resolve('vite')));
const use = async (file) => (await runnerImport(join(client, 'src', file), { root: client, configFile: false, logLevel: 'error' })).module;
const { parseLatest, archiveRangeReader } = await use('map/archives.ts');
const { planArchive, HEAD_BYTES } = await use('offline/archive-plan.ts');
const { cutArchive } = await use('offline/cut-archive.ts');
const { mergeRanges } = await use('offline/ranges.ts');
const { graphTiles, searchFiles } = await use('offline/save-area.ts');

const mb = (bytes) => `${(bytes / 1e6).toFixed(1)} MB`;
const sha256 = (bytes) => createHash('sha256').update(bytes).digest('hex');
const json = (value) => Buffer.from(`${JSON.stringify(value, null, 1)}\n`);

async function get(url, init) {
  for (let attempt = 1; ; attempt++) {
    try {
      const res = await fetch(url, { ...init, signal: AbortSignal.timeout(120_000) });
      if (!res.ok) throw new Error(`${url} answered ${res.status}`);
      const body = await res.arrayBuffer();
      return new Response(body, { status: res.status });
    } catch (error) {
      if (attempt === 4) throw error;
      await new Promise((again) => setTimeout(again, attempt * 1000));
    }
  }
}
const bytesOf = async (url) => Buffer.from(await (await get(url)).arrayBuffer());

/** Results in the order of `items`, a few at a time. */
async function* inOrder(items, job) {
  const running = [];
  for (const item of items) {
    const result = job(item);
    result.catch(() => {}); // reported when its turn comes
    running.push(result);
    if (running.length >= AT_ONCE) yield await running.shift();
  }
  while (running.length) yield await running.shift();
}

const root = options.from.replace(/\/+$/, '');
const latest = JSON.parse(await bytesOf(`${root}/latest.json`));
const archives = parseLatest(latest, root);
if (!archives) throw new Error(`${root}/latest.json is not a list of LANDAS map data`);
const folder = `${root}/${latest.path.replace(/\/+$/, '')}`;
const manifest = JSON.parse(await bytesOf(`${folder}/manifest.json`));
const packs = JSON.parse(await bytesOf(`${folder}/packs/index.json`));

const areas = options.areas.split(',').map((id) => {
  const pack = packs.packs.find((p) => p.id === id.trim());
  if (!pack) throw new Error(`No area "${id}". There are: ${packs.packs.map((p) => p.id).join(', ')}`);
  return { id: pack.id, name: pack.name, bbox: pack.bbox };
});
const boxes = areas.map(({ bbox: [w, s, e, n] }) => [w - MARGIN, s - MARGIN, e + MARGIN, n + MARGIN]);
const unique = (files) => [...new Map(files.map((file) => [file.path, file])).values()];

// 1. What each file will hold.
const readers = Object.fromEntries(LAYERS.map((layer) => [layer, archiveRangeReader(archives[layer], get) ?? (async (start, length) => {
  const res = await get(archives[layer], { headers: { Range: `bytes=${start}-${start + length - 1}` } });
  if (res.status !== 206) throw new Error(`${archives[layer]} does not answer reads of a part`);
  return new Uint8Array(await res.arrayBuffer());
})]));
const cuts = {};
for (const layer of LAYERS) {
  const read = readers[layer];
  const head = await read(0, HEAD_BYTES);
  const tiles = [];
  let header;
  for (const box of boxes) {
    const plan = await planArchive(read, box);
    header = plan.header;
    tiles.push(...plan.found);
  }
  // The whole country from afar, so the map is never empty when someone zooms out.
  const country = await planArchive(read, [header.minLon, header.minLat, header.maxLon, header.maxLat], { maxZoom: Number(options['country-zoom']) });
  tiles.push(...country.found);
  const metadata = header.jsonMetadataLength ? await read(header.jsonMetadataOffset, header.jsonMetadataLength) : new Uint8Array(0);
  cuts[layer] = await cutArchive(head, metadata, tiles);
  console.log(`${layer.padEnd(11)}${mb(cuts[layer].bytes)}`);
}

const graph = JSON.parse(await bytesOf(`${folder}/graph/tiles.json`));
const streets = unique(boxes.flatMap((box) => graphTiles(graph, box)));
const kept = new Set(streets.map((tile) => tile.path));
const at = ['z', 'x', 'y'].map((name) => graph.columns.indexOf(name));
graph.tiles = graph.tiles.filter((tile) => kept.has(`graph/${at.map((i) => tile[i]).join('/')}.bin`));

const places = JSON.parse(gunzipSync(await bytesOf(`${folder}/search/gazetteer.json.gz`)));
const shards = unique(boxes.flatMap((box) => searchFiles(places.shards, box)));
const keptShards = new Set(shards.map((file) => file.path));
places.shards = places.shards.filter(([z, x, y]) => keptShards.has(`search/${z}-${x}-${y}.json.gz`));

const copied = [...streets, ...shards];
console.log(`streets    ${mb(streets.reduce((sum, f) => sum + f.bytes, 0))} in ${streets.length} files`);
console.log(`search     ${mb(shards.reduce((sum, f) => sum + f.bytes, 0))} in ${shards.length} files`);
const expected = LAYERS.reduce((sum, layer) => sum + cuts[layer].bytes, 0) + copied.reduce((sum, f) => sum + f.bytes, 0);
if (expected > Number(options['max-mb']) * 1e6) throw new Error(`This would be ${mb(expected)}, over the limit of ${options['max-mb']} MB (--max-mb)`);
if (options['dry-run']) process.exit(0);

// 2. Write it beside the old copy, which stays until the new one is complete.
const now = new Date();
const version = Number(now.toISOString().replace(/\D/g, '').slice(0, 12));
const path = `data/v${version}/`;
const out = resolve(options.out);
const work = `${out}.new`;
if (existsSync(out) && !existsSync(join(out, 'latest.json'))) throw new Error(`${out} exists and is not a map data folder`);
await rm(work, { recursive: true, force: true });
const files = [];
let total = 0;
async function save(name, body, listed = true) {
  const file = join(work, path, name);
  await mkdir(dirname(file), { recursive: true });
  await writeFile(file, body);
  total += body.byteLength;
  if (listed) files.push({ path: name, bytes: body.byteLength, sha256: sha256(body) });
}

const parts = {};
for (const layer of LAYERS) {
  const { front, copy, bytes } = cuts[layer];
  const dir = `${path}${layer}.pmtiles.gz.parts/`;
  await mkdir(join(work, dir), { recursive: true });
  const whole = createHash('sha256');
  let written = 0;
  let file;
  const write = async (chunk) => {
    whole.update(chunk);
    for (let done = 0; done < chunk.byteLength; ) {
      const room = PART_BYTES - (written % PART_BYTES);
      if (room === PART_BYTES) {
        await file?.close();
        file = await open(join(work, dir, `${written}.gz`), 'w');
      }
      const piece = chunk.subarray(done, done + room);
      await file.writeFile(piece);
      written += piece.byteLength;
      done += piece.byteLength;
    }
  };
  await write(front);
  // Tiles close together come in one read. `copy` follows the published order, so the blocks do too.
  const blocks = mergeRanges(copy);
  let next = 0;
  for await (const { block, body } of inOrder(blocks, async (block) => ({ block, body: await readers[layer](block.start, block.length) }))) {
    if (body.byteLength !== block.length) throw new Error(`${layer}: a read came back short`);
    const chunks = [];
    for (; next < copy.length && copy[next].start >= block.start && copy[next].start + copy[next].length <= block.start + block.length; next++) {
      chunks.push(body.subarray(copy[next].start - block.start, copy[next].start - block.start + copy[next].length));
    }
    await write(Buffer.concat(chunks));
  }
  await file.close();
  if (next !== copy.length || written !== bytes) throw new Error(`${layer}: ${written} bytes written, ${bytes} expected`);
  files.push({ path: `${layer}.pmtiles`, bytes, sha256: whole.digest('hex') });
  parts[layer] = { bytes, part_bytes: PART_BYTES, dir };
  total += bytes;
  console.log(`${layer} written`);
}

for await (const { file, body } of inOrder(copied, async (file) => ({ file, body: await bytesOf(`${folder}/${file.path}`) }))) {
  if (body.byteLength !== file.bytes) throw new Error(`${file.path} is ${body.byteLength} bytes, ${file.bytes} expected`);
  await save(file.path, body);
}
await save('graph/tiles.json', Buffer.from(JSON.stringify(graph)));
await save('search/gazetteer.json.gz', gzipSync(JSON.stringify(places), { level: 9 }));
for (const name of ['coverage.json', 'coverage-areas.json', 'places/stops.json']) await save(name, await bytesOf(`${folder}/${name}`));

// Only areas that lie inside the copy can be downloaded from it to a phone.
const inside = ([w, s, e, n]) => boxes.some((box) => w >= box[0] && s >= box[1] && e <= box[2] && n <= box[3]);
const own = packs.packs.filter((pack) => inside(pack.bbox));
for (const pack of own) await save(pack.manifest, await bytesOf(`${folder}/${pack.manifest}`));
await save('packs/index.json', json({ ...packs, data_version: version, packs: own }));

const cutFrom = { url: root, data_version: latest.data_version, areas };
await save('manifest.json', json({ ...manifest, data_version: version, built: now.toISOString(), cut_from: cutFrom, files }), false);
const attribution = Buffer.from(credits(manifest));
await writeFile(join(work, 'ATTRIBUTION.txt'), attribution);
total += attribution.byteLength;
await writeFile(join(work, 'latest.json'), json({
  format: latest.format,
  format_version: latest.format_version,
  data_version: version,
  path,
  manifest: `${path}manifest.json`,
  packs_index: `${path}packs/index.json`,
  archive_suffix: '.gz',
  archives: Object.fromEntries(LAYERS.map((layer) => [layer, `${path}${layer}.pmtiles.gz`])),
  parts,
  areas,
  country_zoom: Number(options['country-zoom']),
  extract_date: latest.extract_date,
  built: latest.built,
  published: now.toISOString(),
  total_bytes: total,
  previous: null,
}));
await rm(out, { recursive: true, force: true });
await rename(work, out);
console.log(`${out}: ${areas.map((area) => area.name).join(' and ')}, ${mb(total)}`);

/** The notices that have to travel with the data. */
function credits({ sources, extract_date: date }) {
  return `Map data of LANDAS for ${areas.map((area) => area.name).join(' and ')}

This folder is a part of the map data published at ${root}
made on ${now.toISOString().slice(0, 10)} from the OpenStreetMap extract of ${date}.

Streets, buildings, places, borders and the base map
  (c) OpenStreetMap contributors, https://www.openstreetmap.org/copyright
  Open Database License 1.0, https://opendatacommons.org/licenses/odbl/1-0/
  The extract comes from Geofabrik, https://download.geofabrik.de/asia/philippines.html
  The base map is cut from the daily tiles of Protomaps, https://protomaps.com/
  These files are databases derived from OpenStreetMap and stay under the ODbL. If you share them or data made from
  them, credit OpenStreetMap contributors and keep this license.

Flood areas
  Project NOAH, UP NOAH Center and PAGASA, https://noah.up.edu.ph/
  Open Database License 1.0. They show where floods are likely, never where there is water now.

Place names and codes
  Philippine Standard Geographic Code, Philippine Statistics Authority, https://psa.gov.ph/classification/psgc

Slope cautions
  Copernicus GLO-30, ${sources.terrain.url}
  ${sources.terrain.notice}
  ${sources.terrain.liability}
`;
}
