/** Whether the server and the map data can be reached, as the browser sees it (`navigator.onLine` and its events). */
import { useSyncExternalStore } from 'react';
import { hasLocalData } from '../map/data-url';

function subscribe(l: () => void): () => void {
  window.addEventListener('online', l);
  window.addEventListener('offline', l);
  return () => {
    window.removeEventListener('online', l);
    window.removeEventListener('offline', l);
  };
}

/** A computer that runs LANDAS with its own map data needs no connection, also when the browser reports none. */
export const isOnline = (): boolean => navigator.onLine || (hasLocalData() && /^(localhost|127\.0\.0\.1|\[::1\])$/.test(location.hostname));

export function useOnline(): boolean {
  return useSyncExternalStore(subscribe, isOnline, () => true);
}
