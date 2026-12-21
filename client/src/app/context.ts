/**
 * What the server tells the map screens about this visit: Views/Shared/_MapContext.cshtml writes it into the page as
 * JSON. Everything here is optional, so the screens still open on a page without it.
 */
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
  return (current ??= readContext(globalThis.document?.getElementById?.('landas-context')?.textContent));
}

/** The header ASP.NET Core checks on every POST, PUT and DELETE. */
export function writeHeaders(): Record<string, string> {
  return { RequestVerificationToken: pageContext().antiforgeryToken };
}
