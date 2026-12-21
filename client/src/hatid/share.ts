import { useSyncExternalStore } from 'react';

/**
 * The walk being shared from this phone. `wwwroot/js/hatid` does the sharing on every page of the site; the map screens
 * only need to know that it is on, and say when the walker arrived.
 */
export type SharedNow = { sharing: boolean; ended: 'arrived' | 'stopped' | null };

const STORED = 'landas-hatid-share-v1';

/** Also before the page's own sharing script has said so. */
export function isSharing(): boolean {
  try {
    return localStorage.getItem(STORED) !== null;
  } catch {
    return false;
  }
}

let now: SharedNow = { sharing: isSharing(), ended: null };

function subscribe(listener: () => void) {
  const hear = (event: Event) => {
    now = (event as CustomEvent<SharedNow>).detail;
    listener();
  };
  window.addEventListener('hatid:changed', hear);
  return () => window.removeEventListener('hatid:changed', hear);
}

export const useHatid = (): SharedNow => useSyncExternalStore(subscribe, () => now);

/**
 * Ends the share: people with the link see that the walker arrived. The arrival is kept with the share first, so with no
 * signal, or when this page closes too early, the sharing script of the next page still sends it.
 */
export function sayArrived(): void {
  try {
    const share = JSON.parse(localStorage.getItem(STORED) ?? 'null') as object | null;
    if (share) localStorage.setItem(STORED, JSON.stringify({ ...share, arrived: true }));
  } catch {
    /* storage is off: only this page can say it */
  }
  window.dispatchEvent(new Event('hatid:arrived'));
}
