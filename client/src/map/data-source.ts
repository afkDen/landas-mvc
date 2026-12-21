/**
 * Where the current map data lives.
 *
 * The published root (GitHub Pages) has `latest.json`, which names the versioned folder (`data/v{n}/`) and the three
 * national archives. The local stand-in (`/data` on the dev and e2e servers) has the flat pipeline output instead.
 */
import { flatArchives, latestJson, parseLatest, type MapArchives } from './archives';
import { dataBaseUrl } from './data-url';

export interface DataSource {
  /** The data root, e.g. https://afkden.github.io/landas-mvc or http://localhost:4173/data. */
  root: string;
  /** The folder that holds graph/, search/, coverage.json and packs/ (the versioned folder when published). */
  folder: string;
  /** Path of `folder` relative to `root` ('' for the flat local layout, 'data/v202612141143' when published). */
  prefix: string;
  /** `data_version` from latest.json; null for the flat local layout. */
  dataVersion: number | null;
  archives: MapArchives;
  /** The latest.json this source was read from; null for a guess. */
  latest: unknown;
}

type Fetch = (input: string, init?: RequestInit) => Promise<Response>;

export function sourceFromLatest(root: string, json: unknown): DataSource | null {
  const archives = parseLatest(json, root);
  if (!archives) return null;
  const j = json as { path: string; data_version?: number };
  const prefix = j.path.replace(/^\/+|\/+$/g, '');
  return {
    root,
    folder: `${root}/${prefix}`,
    prefix,
    dataVersion: typeof j.data_version === 'number' ? j.data_version : null,
    archives,
    latest: json,
  };
}

export function flatSource(root: string): DataSource {
  return { root, folder: root, prefix: '', dataVersion: null, archives: flatArchives(root), latest: null };
}

async function readLatest(root: string, ownFetch?: Fetch): Promise<unknown> {
  if (!ownFetch) return latestJson(root);
  const res = await ownFetch(`${root}/latest.json`, { cache: 'no-cache' });
  return res.ok && /json/i.test(res.headers.get('content-type') ?? '') ? res.json() : null;
}

let shared: Promise<DataSource> | null = null;

/** Reads latest.json once per page; falls back to the flat local layout. Never throws. */
export function resolveDataSource(root = dataBaseUrl(), ownFetch?: Fetch): Promise<DataSource> {
  if (root === dataBaseUrl() && shared) return shared;
  const p = (async () => {
    try {
      const src = sourceFromLatest(root, await readLatest(root, ownFetch));
      if (src) return src;
    } catch {
      /* no signal and nothing saved: the flat layout is the only guess left */
    }
    return flatSource(root);
  })();
  if (root === dataBaseUrl()) {
    shared = p;
    // A failed guess is not kept: the next call reads latest.json again.
    void p.then((s) => {
      if (!s.latest) shared = null;
    });
  }
  return p;
}
