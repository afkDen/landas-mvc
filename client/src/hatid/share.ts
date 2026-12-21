import { useSyncExternalStore } from 'react';

/**
 * The walk being shared from this phone. `wwwroot/js/hatid` does the sharing on every page of the site; the map screens
 * only need to know that it is on, and say when the walker arrived.
 */
export type SharedNow = { sharing: boolean; ended: 'arrived' | 'stopped' | null };

/** Also before the page's own sharing script has said so. */
export function isSharing(): boolean {
  try {
    return localStorage.getItem('landas-hatid-share-v1') !== null;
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

/** Ends the share: people with the link see that the walker arrived. */
export const sayArrived = (): boolean => window.dispatchEvent(new Event('hatid:arrived'));
