/**
 * What this browser keeps for one person. Every page of the server names the account it was made for; when that is no
 * longer the account these copies belong to, they are removed before anything reads them. Saved map areas stay: they
 * are public map data.
 */
export const ACCOUNT_KEY = 'landas.account.v1';
/** The account's needs and saved places, for the map without a signal. */
export const COPY_KEY = 'landas.account.copy.v1';

/** Reads of the map this device has seen. They tell where someone looked. */
export const SEEN_CACHE = 'landas-seen';

/** A walk being shared (wwwroot/js/hatid). It holds the walker's name and the key of the link. */
const SHARE_KEY = 'landas-hatid-share-v1';
const SHARE_OWNER_KEY = 'landas.share.owner.v1';

const PRIVATE_KEYS = [
  COPY_KEY,
  'landas.trip.v1',
  'landas.pins.v1',
  'landas.map.view.v1',
  'landas.profile.active.v1',
  'landas.keep.asked.v1',
  'landas:plan:saved',
  'landas:places:shortcuts.v1',
  'landas:trips:recent.v1',
  'landas:search:recent',
];
const PRIVATE_PREFIX = 'landas:plan:avoid:';

/** The part of Storage used here, written out because the service worker reads this file too and has no Storage. */
interface Store {
  readonly length: number;
  key(index: number): string | null;
  getItem(key: string): string | null;
  setItem(key: string, value: string): void;
  removeItem(key: string): void;
}

/** `sharing`: also a walk being shared. */
export function clearPrivate(store: Store, sharing = true): void {
  const keys = Array.from({ length: store.length }, (_, i) => store.key(i) ?? '');
  for (const key of keys) if (PRIVATE_KEYS.includes(key) || key.startsWith(PRIVATE_PREFIX)) store.removeItem(key);
  store.removeItem(ACCOUNT_KEY);
  if (sharing) {
    store.removeItem(SHARE_KEY);
    store.removeItem(SHARE_OWNER_KEY);
  }
}

/**
 * Sets the store to the account of this page ('' without one). True when another account's copies were removed. What a
 * visitor kept before signing in stays: the server offers to move it into the account.
 *
 * A walk being shared survives a session that ended, since its walker is asked to sign in again to go on. Nobody else may
 * find it.
 */
export function settleAccount(store: Store, account: string): boolean {
  const before = store.getItem(ACCOUNT_KEY);
  const other = !!before && before !== account;
  if (before && store.getItem(SHARE_KEY) && !store.getItem(SHARE_OWNER_KEY)) store.setItem(SHARE_OWNER_KEY, before);
  if (other) clearPrivate(store, false);
  if (account) {
    store.setItem(ACCOUNT_KEY, account);
    const owner = store.getItem(SHARE_OWNER_KEY);
    if (owner && owner !== account) store.removeItem(SHARE_KEY);
    if (store.getItem(SHARE_KEY)) store.setItem(SHARE_OWNER_KEY, account);
    else store.removeItem(SHARE_OWNER_KEY);
  }
  return other;
}
