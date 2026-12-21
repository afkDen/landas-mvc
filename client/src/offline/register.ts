/**
 * The page's side of the service worker: starting it, and moving to a new version. A new version downloads in the
 * background and waits. It takes over when the app opens, before anything is drawn, or when a person returns after a
 * minute to a screen where nothing can be lost. The new service worker has the last word: it knows the other tabs.
 */
import { isLowData } from '../app/low-data';
import { whenIdle } from '../app/quiet';
import { isSharing } from '../hatid/share';
import { readsBeforeWorker } from '../map/archives';
import { dataBaseUrl } from '../map/data-url';
import { canReload } from './rules';

const AWAY_MS = 60_000;
const CHECK_EVERY_MS = 30 * 60_000;
const ANSWER_MS = 1000;
const TAKE_OVER_MS = 5000;

const supported = 'serviceWorker' in navigator && 'caches' in window;

/** Asks the waiting version to take over. True when it did: the page is then reloading. */
export async function switchToNewVersion(): Promise<boolean> {
  if (!supported || !navigator.serviceWorker.controller || isSharing()) return false;
  const waiting = (await navigator.serviceWorker.getRegistration().catch(() => undefined))?.waiting;
  if (!waiting) return false;
  const tookOver = new Promise<boolean>((resolve) => {
    navigator.serviceWorker.addEventListener('controllerchange', () => resolve(true), { once: true });
    setTimeout(() => resolve(false), ANSWER_MS + TAKE_OVER_MS);
  });
  const agreed = await new Promise<boolean>((resolve) => {
    const { port1, port2 } = new MessageChannel();
    port1.onmessage = (event) => resolve(event.data === true);
    setTimeout(() => resolve(false), ANSWER_MS);
    waiting.postMessage({ type: 'USE_NEW_VERSION' }, [port2]);
  });
  if (!agreed || !(await tookOver)) return false;
  location.reload();
  return true;
}

/** Looks for a new version now and then, and moves to it when a person returns to the app. */
function watchForNewVersion(): void {
  let leftAt = Date.now();
  let checkedAt = Date.now();
  document.addEventListener('visibilitychange', () => {
    const now = Date.now();
    if (document.visibilityState === 'hidden') {
      leftAt = now;
      return;
    }
    if (now - checkedAt > CHECK_EVERY_MS) {
      checkedAt = now;
      void navigator.serviceWorker.getRegistration().then((r) => r?.update()).catch(() => undefined);
    }
    if (now - leftAt > AWAY_MS && canReload(location.pathname)) void switchToNewVersion();
  });
}

/**
 * On a first visit the map was read before there was a service worker to keep it. The same reads again, now through the
 * worker, come from the browser's own cache.
 */
function keepFirstView(): void {
  const root = dataBaseUrl();
  const files = performance.getEntriesByType('resource').map((entry) => entry.name).filter((name) => name.startsWith(root) && !name.includes('.pmtiles'));
  const reads: [string, RequestInit?][] = [...new Set(files)].map((url) => [url]);
  for (const { url, headers } of readsBeforeWorker()) reads.push([url, { headers }]);
  for (const [url, init] of reads) whenIdle(() => void fetch(url, init).then((res) => res.arrayBuffer()).catch(() => undefined), 5000);
}

let started = false;

/**
 * Starts the service worker. With low data it waits for `asked`: the app's own files are about 2 MB, so they come only
 * with a saved area.
 */
export function startOffline(asked = false): void {
  if (started || !supported || (isLowData() && !asked)) return;
  started = true;
  const first = !navigator.serviceWorker.controller;
  if (first) navigator.serviceWorker.addEventListener('controllerchange', keepFirstView, { once: true });
  void navigator.serviceWorker.register('/app/sw.js', { scope: '/', updateViaCache: 'none' }).then(async () => {
    const { active } = await navigator.serviceWorker.ready;
    active?.postMessage({ type: 'LANGUAGE', language: document.documentElement.lang });
    active?.postMessage({ type: 'REFRESH_PAGES' });
  }).catch(() => undefined); // a private window: the app works, but only with a signal
  watchForNewVersion();
}
