/**
 * The walking needs every screen plans with. The account's own needs come with the page; without an account, the choice
 * kept on this device counts, then `?profile=` in the address, then the standard needs. Needs are changed on a page of
 * the server, so they stay the same while a map screen is open.
 */
import { buildProfile, isBase, isSaved, type Saved } from '../profiles/saved';
import { BASE_PROFILES } from '../routing/profiles';
import type { Profile } from '../routing/types';
import { pageContext } from './context';

/** `{ "id": "wheelchair", "saved": [] }`; `saved` holds needs with the walker's own limits, named by `id`. */
export const DEVICE_KEY = 'landas.profile.active.v1';

function onDevice(): { id: string; saved: Saved[] } | null {
  try {
    const kept = JSON.parse(localStorage.getItem(DEVICE_KEY) ?? 'null') as { id?: unknown; saved?: unknown } | null;
    if (typeof kept?.id === 'string') return { id: kept.id, saved: Array.isArray(kept.saved) ? kept.saved.filter(isSaved) : [] };
  } catch {
    /* storage blocked or damaged */
  }
  return null;
}

function find(): { profile: Profile; name?: string } {
  const account = pageContext().needs;
  if (isSaved(account?.own)) return { profile: buildProfile(account.own), name: account.own.name };
  if (isBase(account?.base)) return { profile: BASE_PROFILES[account.base] };
  const kept = onDevice();
  const own = kept?.saved.find((s) => s.id === kept.id);
  if (own) return { profile: buildProfile(own), name: own.name };
  const asked = new URLSearchParams(globalThis.location?.search).get('profile');
  const base = isBase(kept?.id) ? kept.id : isBase(asked) ? asked : 'standard';
  return { profile: BASE_PROFILES[base] };
}

const current = find();

export const activeProfile = (): Profile => current.profile;

/** What the walker called these needs, or undefined for one of the ready-made sets. */
export const activeProfileName = (): string | undefined => current.name;
