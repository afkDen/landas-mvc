import { activeProfile } from '../app/active-profile';
import { m } from '../i18n';
import type { SearchResult } from '../search/engine';
import type { AvoidOverride, LngLat, MessageKey, Profile, Reason, Route } from './types';

export type Places = { from?: SearchResult; to?: SearchResult };
type Walk = Required<Places> & { route: Route; profile: Profile; avoid: AvoidOverride[] };

type Trip = { places: Places; departure?: string; walk?: Walk };

/**
 * The walk being planned or walked. It lives in memory; when the walker opens one of the server's pages and comes back,
 * it is handed over through this tab's own storage, which is emptied as soon as it is read.
 */
const HANDOVER = 'landas.trip.v1';

function takeOver(): Trip {
  try {
    const kept = JSON.parse(sessionStorage.getItem(HANDOVER) ?? 'null') as Trip | null;
    sessionStorage.removeItem(HANDOVER);
    if (!kept?.places) return { places: {} };
    // Needs changed in between: the places stay, but the walk was planned for someone else's limits.
    if (JSON.stringify(kept.walk?.profile) !== JSON.stringify(activeProfile())) delete kept.walk;
    else kept.walk!.profile = activeProfile();
    return kept;
  } catch {
    return { places: {} };
  }
}

export const trip: Trip = takeOver();

if (typeof window !== 'undefined' && typeof window.addEventListener === 'function') {
  window.addEventListener('pagehide', () => {
    try {
      if (trip.places.from || trip.places.to) sessionStorage.setItem(HANDOVER, JSON.stringify(trip));
    } catch {
      /* storage blocked: the walk is planned again after coming back */
    }
  });
}

/** A spot chosen on the map, as a place. */
export function pin(point: LngLat, name: string): SearchResult {
  return {
    lon: point.lon,
    lat: point.lat,
    id: 'pin:' + point.lon + ',' + point.lat,
    name,
    area: '',
    kind: 'pin',
    approx: false,
    fromDevice: true,
  };
}

export function message(key: MessageKey, params: Reason['params'] = {}) {
  return (m[key] as (values: typeof params) => string)(params);
}

export function reasonText(reason: Reason) {
  return message(reason.key, reason.params);
}

/** Shared 6..40 cell count used by both the checked summary band and the scrubbable habi strip. */
export function routeStripCellCount(distanceM: number): number {
  if (!Number.isFinite(distanceM) || distanceM <= 0) return 0;
  return Math.min(40, Math.max(6, Math.ceil(distanceM / (distanceM > 2000 ? 100 : 50))));
}
