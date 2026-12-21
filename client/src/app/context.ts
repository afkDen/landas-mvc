/**
 * What the server tells the map screens about this visit: Views/Shared/_MapContext.cshtml writes it into the page as
 * JSON. Everything here is optional, so the screens still open on a page without it.
 */
import { ACCOUNT_KEY, COPY_KEY } from '../offline/private-data';
import type { SearchResult } from '../search/engine';

export interface ServerPlace extends SearchResult {
  /** Home or work, when the walker marked it so. */
  shortcut: 'home' | 'work' | null;
}

export interface PageContext {
  /** The signed-in person, or null. */
  user: { name: string } | null;
  language: 'en' | 'fil' | null;
  theme: 'auto' | 'light' | 'dark' | 'night' | null;
  /** The walking needs in use on this account: a ready-made set, or `own` limits. active-profile.ts checks them. */
  needs: { base: unknown; own: unknown } | null;
  savedPlaces: ServerPlace[];
  /** Sent back with every write, so the server knows the request came from this page. */
  antiforgeryToken: string;
}

const EMPTY: PageContext = { user: null, language: null, theme: null, needs: null, savedPlaces: [], antiforgeryToken: '' };

/** What the map keeps of an account for use without a signal. */
type Copy = Pick<PageContext, 'user' | 'needs' | 'savedPlaces'> & { account: string };

/**
 * A page kept for use without a signal knows no account. Its needs and places come from this device's own copy, when
 * that belongs to the account last seen here; a page from the server brings that copy up to date.
 */
function withCopy(context: PageContext, kept: boolean, store: Storage): PageContext {
  const account = store.getItem(ACCOUNT_KEY);
  if (kept) {
    const copy = JSON.parse(store.getItem(COPY_KEY) ?? 'null') as Copy | null;
    return copy && copy.account === account ? readContext(JSON.stringify({ ...context, ...copy })) : context;
  }
  const { user, needs, savedPlaces } = context;
  if (user && account) store.setItem(COPY_KEY, JSON.stringify({ account, user, needs, savedPlaces } satisfies Copy));
  return context;
}

export function readContext(json: string | null | undefined): PageContext {
  if (!json) return EMPTY;
  let raw: Partial<PageContext>;
  try {
    raw = JSON.parse(json) as Partial<PageContext>;
  } catch {
    return EMPTY;
  }
  return {
    user: typeof raw?.user?.name === 'string' ? { name: raw.user.name } : null,
    language: raw?.language === 'en' || raw?.language === 'fil' ? raw.language : null,
    theme: raw?.theme && ['auto', 'light', 'dark', 'night'].includes(raw.theme) ? raw.theme : null,
    needs: raw?.needs ?? null,
    savedPlaces: Array.isArray(raw?.savedPlaces) ? raw.savedPlaces.filter((p) => !!p?.id && Number.isFinite(p.lon) && Number.isFinite(p.lat)).map((p) => ({ ...p, fromDevice: false, approx: false })) : [],
    antiforgeryToken: typeof raw?.antiforgeryToken === 'string' ? raw.antiforgeryToken : '',
  };
}

let current: PageContext | null = null;

export function pageContext(): PageContext {
  if (current) return current;
  const json = globalThis.document?.getElementById?.('landas-context')?.textContent;
  current = readContext(json);
  try {
    current = withCopy(current, isKeptPage(), localStorage);
  } catch {
    /* storage blocked: nothing is kept */
  }
  return current;
}

/** True on a page that opened from this device instead of the server. */
export const isKeptPage = () => document.documentElement.dataset.keptPage !== undefined;

/**
 * A kept page cannot send anything: it has no form token. Once there is a signal again it asks who is signed in and
 * takes the server's answer.
 */
export async function reconnect(): Promise<void> {
  if (!isKeptPage() || navigator.onLine === false) return;
  const res = await fetch('/api/map/context', { cache: 'no-store' }).catch(() => null);
  if (res?.ok) current = { ...pageContext(), antiforgeryToken: readContext(await res.text()).antiforgeryToken };
}

/** The header ASP.NET Core checks on every POST, PUT and DELETE. */
export function writeHeaders(): Record<string, string> {
  return { RequestVerificationToken: pageContext().antiforgeryToken };
}
