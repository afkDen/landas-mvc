/// <reference lib="webworker" />
/**
 * The service worker, built on its own as /app/sw.js for the whole site.
 *
 * 1. The map screens and the "no signal" page are kept as copies without an account, in both languages, with every file
 *    they need. Pages always come from the server first; a copy opens only when the server does not answer.
 * 2. Map data is answered from saved areas, then from what this device has already seen, then from the network.
 * 3. Everything else (accounts, staff pages, shared walks, the API, every form) goes to the server and is never kept.
 */
import { partOf } from '../map/archives';
import { LOCAL_DATA_PATH } from '../map/data-url';
import { AREAS_CACHE, AREAS_CHANNEL, indexOf, listAreas, type AreaIndex } from './areas';
import { SEEN_CACHE } from './private-data';
import { findBlock, parseRange } from './ranges';
import { NO_SIGNAL, PAGES, filesIn, filesInCss, filesInScript, hasFixedContent, isPublicFile, mayTakeOver, neutralPage, pageFor } from './rules';
import { partial, readSeen } from './seen';

declare const self: ServiceWorkerGlobalScope;
/** Filled in by the build: every built file with a mark that changes with its content ('' when its name does). */
declare const __APP_FILES__: [url: string, mark: string][];
declare const __APP_VERSION__: string;

const FILES = __APP_FILES__;
const APP = `landas-app-${__APP_VERSION__}`;
const MARKS = '/offline/marks';
const LANGUAGE = '/offline/language';
const PAGES_KEPT_AT = '/offline/pages-kept-at';
/** The published map data, and the copy this server may have. A page uses one of them. */
const DATA_ROOTS = [import.meta.env.VITE_DATA_BASE_URL as string, `${self.location.origin}${LOCAL_DATA_PATH}`];
/** A slow server gets this long before the kept map opens. */
const PATIENCE_MS = 6000;
const FILE_PATIENCE_MS = 2000;
const PAGES_FRESH_MS = 6 * 3_600_000;

type Language = 'en' | 'fil';
const pageKey = (language: Language, page: string) => `/offline/pages/${language}${page}`;

async function inGroups<T>(items: readonly T[], job: (item: T) => Promise<unknown>): Promise<void> {
  for (let i = 0; i < items.length; i += 6) await Promise.all(items.slice(i, i + 6).map(job));
}

async function get(url: string, init?: RequestInit): Promise<Response> {
  const res = await fetch(url, { cache: 'no-cache', ...init });
  if (!res.ok) throw new Error(`${url} answered ${res.status}`);
  return res;
}

/** The built files. One the previous version already holds is copied instead of downloaded. */
async function keepApp(): Promise<void> {
  const app = await caches.open(APP);
  const older = (await caches.keys()).filter((name) => name.startsWith('landas-app-') && name !== APP);
  const previous = older.length ? await caches.open(older.at(-1)!) : null;
  const marks = new Map((await (await previous?.match(MARKS))?.json()) as typeof __APP_FILES__ | undefined);
  await inGroups(FILES, async ([url, mark]) => {
    const same = marks.get(url) === mark ? await previous!.match(url) : undefined;
    await app.put(url, same ?? (await get(url)));
  });
  await app.put(MARKS, Response.json(FILES));
}

/** The pages, asked for without cookies, so the server answers as it does for someone without an account. */
async function keepPages(): Promise<void> {
  const app = await caches.open(APP);
  const files = new Set<string>();
  const pages: [string, Response][] = [];
  for (const language of ['en', 'fil'] as const) {
    await inGroups(PAGES, async (page) => {
      const res = await get(page, { credentials: 'omit', cache: 'no-store', headers: { 'Accept-Language': language === 'fil' ? 'fil-PH' : 'en-PH' } });
      const html = neutralPage(await res.text(), language);
      filesIn(html).forEach((file) => files.add(file));
      pages.push([pageKey(language, page), new Response(html, { headers: res.headers })]);
    });
  }
  files.add('/icons/sprite.svg');
  const seen = new Set<string>();
  const keep = async (file: string): Promise<void> => {
    if (seen.has(file)) return;
    seen.add(file);
    if (hasFixedContent(new URL(file, self.location.origin)) && (await app.match(file))) return;
    const res = await get(file);
    const text = /\.(css|js)(\?|$)/.test(file) ? await res.clone().text() : '';
    await app.put(file, res);
    await inGroups(/\.css(\?|$)/.test(file) ? filesInCss(text, res.url) : filesInScript(text, res.url), keep);
  };
  await inGroups([...files], keep);
  // The pages come last, so a kept page always has its files.
  for (const [key, page] of pages) await app.put(key, page);
  await app.put(PAGES_KEPT_AT, new Response(String(Date.now())));
}

async function refreshPages(): Promise<void> {
  const kept = await (await caches.open(APP)).match(PAGES_KEPT_AT);
  if (Date.now() - Number(await kept?.text()) > PAGES_FRESH_MS) await keepPages();
}

async function keptPage(page: string): Promise<Response | undefined> {
  const app = await caches.open(APP);
  const language = ((await (await app.match(LANGUAGE))?.text()) ?? 'en') as Language;
  return app.match(pageKey(language, page));
}

/** The server's page. When it does not answer: the kept copy, or the page that says there is no signal. */
async function page(event: FetchEvent): Promise<Response> {
  const own = pageFor(new URL(event.request.url).pathname);
  const fromServer = (async () => ((await event.preloadResponse) as Response | undefined) ?? fetch(event.request))();
  let timer: ReturnType<typeof setTimeout> | undefined;
  const patience = new Promise<Response | undefined>((resolve) => {
    if (own) timer = setTimeout(() => void keptPage(own).then(resolve), PATIENCE_MS);
  });
  try {
    const res = (await Promise.race([fromServer, patience])) ?? (await fromServer);
    // 502 to 504: something before the server answered, not LANDAS.
    return res.status >= 502 && res.status <= 504 ? ((await keptPage(own ?? NO_SIGNAL)) ?? res) : res;
  } catch (error) {
    const kept = await keptPage(own ?? NO_SIGNAL);
    if (kept) return kept;
    throw error;
  } finally {
    clearTimeout(timer);
  }
}

async function publicFile(request: Request): Promise<Response> {
  const app = await caches.open(APP);
  const hit = await app.match(request.url);
  if (hit && hasFixedContent(new URL(request.url))) return hit;
  let timer: ReturnType<typeof setTimeout> | undefined;
  const patience = new Promise<Response>((resolve) => {
    if (hit) timer = setTimeout(() => resolve(hit), FILE_PATIENCE_MS);
  });
  try {
    return await Promise.race([fetch(request), patience]);
  } catch (error) {
    // Another version of a style or picture is better than none.
    const near = hit ?? (await app.match(request.url, { ignoreSearch: true }));
    if (near) return near;
    throw error;
  } finally {
    clearTimeout(timer);
  }
}

const areas = new Map<string, Promise<AreaIndex>>();
function areasFrom(root: string): Promise<AreaIndex> {
  let index = areas.get(root);
  if (!index) areas.set(root, (index = listAreas().catch(() => []).then((all) => indexOf(all, root))));
  return index;
}
new BroadcastChannel(AREAS_CHANNEL).onmessage = () => areas.clear();

/** What the saved areas hold of this read. Reads of a split archive's part are reads of the archive further on. */
async function fromAreas(request: Request, root: string, path: string): Promise<Response | null> {
  const index = await areasFrom(root);
  const header = request.headers.get('Range');
  if (!header) {
    if (!index.files.has(request.url)) return null;
    const file = await (await caches.open(AREAS_CACHE)).match(request.url);
    return file ? new Response(file.body, { headers: { 'Content-Type': path.endsWith('.json') ? 'application/json' : 'application/octet-stream', 'X-Saved-Area': '1' } }) : null;
  }
  const range = parseRange(header);
  if (!range) return null;
  const part = partOf(path);
  const start = range.start + (part?.offset ?? 0);
  const block = findBlock(index.blocks.get(part?.archive ?? path) ?? [], { start, length: range.length });
  const body = block && (await (await caches.open(AREAS_CACHE)).match(block.key))?.blob();
  return body ? partial((await body).slice(start - block.start, start - block.start + range.length), range.start) : null;
}

async function mapData(request: Request, root: string): Promise<Response> {
  const path = request.url.slice(root.length + 1).split(/[?#]/)[0]!;
  const seen = await caches.open(SEEN_CACHE);
  if (path === 'latest.json') {
    return readSeen(request, path, { ...seenOf(seen), match: async (key) => {
      const { latest } = await areasFrom(root);
      return latest ? Response.json(latest) : seen.match(key);
    } });
  }
  return (await fromAreas(request, root, path)) ?? readSeen(request, path, seen);
}
const seenOf = (cache: Cache) => ({
  put: (key: RequestInfo | URL, res: Response) => cache.put(key, res), keys: () => cache.keys(), delete: (key: RequestInfo | URL) => cache.delete(key),
});

self.addEventListener('fetch', (event) => {
  const { request } = event;
  if (request.method !== 'GET') return;
  const url = new URL(request.url);
  const root = DATA_ROOTS.find((address) => request.url.startsWith(`${address}/`));
  if (root) {
    // A download of an area is kept by the page that asked for it.
    if (request.cache !== 'no-store') event.respondWith(mapData(request, root));
  } else if (url.origin !== self.location.origin) return;
  else if (request.mode === 'navigate') event.respondWith(page(event));
  else if (isPublicFile(url.pathname)) event.respondWith(publicFile(request));
});

/**
 * Taking over from an older version. A page must never mix two builds, so every open tab reloads when this one starts,
 * and it starts only when no tab would lose something. A page asks (register.ts); it then reloads itself.
 */
let toReload: string[] = [];

const tabs = () => self.clients.matchAll({ type: 'window', includeUncontrolled: true });

async function answerSwitch(event: ExtendableMessageEvent): Promise<void> {
  const others = (await tabs()).filter((tab) => tab.id !== (event.source as WindowClient | null)?.id);
  const agreed = mayTakeOver(others.map((tab) => new URL(tab.url).pathname));
  if (agreed) toReload = others.map((tab) => tab.id);
  // The answer goes first: once this version is active, the page that waits for it is gone.
  event.ports[0]?.postMessage(agreed);
  if (agreed) await self.skipWaiting();
}

self.addEventListener('install', (event) => {
  event.waitUntil(
    keepApp().then(keepPages).then(() => {
      // The first version starts at once, so the next visit opens without a signal.
      if (!self.registration.active) return self.skipWaiting();
    }),
  );
});

self.addEventListener('activate', (event) => {
  event.waitUntil(
    (async () => {
      const old = (await caches.keys()).filter((name) => name.startsWith('landas-app-') && name !== APP);
      const app = await caches.open(APP);
      for (const name of old) {
        const language = await (await caches.open(name)).match(LANGUAGE);
        if (language) await app.put(LANGUAGE, language);
        await caches.delete(name);
      }
      await self.registration.navigationPreload?.enable();
      await self.clients.claim();
      // Not awaited: a reloading tab waits for this version to be active, so waiting for the tab would block both.
      for (const tab of await tabs()) if (toReload.includes(tab.id)) void tab.navigate(tab.url).catch(() => null);
    })(),
  );
});

self.addEventListener('message', (event) => {
  const { type, language } = event.data as { type: string; language?: string };
  if (type === 'USE_NEW_VERSION') event.waitUntil(answerSwitch(event));
  if (type === 'LANGUAGE' && (language === 'en' || language === 'fil')) {
    event.waitUntil(caches.open(APP).then((app) => app.put(LANGUAGE, new Response(language))));
  }
  if (type === 'REFRESH_PAGES') event.waitUntil(refreshPages().catch(() => undefined));
});
