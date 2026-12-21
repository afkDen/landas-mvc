import { useSyncExternalStore } from 'react';
import { isLowData, LOW_DATA_KEY } from './low-data';

function subscribe(changed: () => void): () => void {
  const onStorage = (event: StorageEvent) => {
    if (event.key === LOW_DATA_KEY) changed();
  };
  window.addEventListener('storage', onStorage);
  return () => window.removeEventListener('storage', onStorage);
}

/** Low-data mode, following a change made in another tab. */
export const useLowData = (): boolean => useSyncExternalStore(subscribe, isLowData, () => false);
