/** What the service worker may keep, what it answers with and when it may take over. Plain functions, no browser. */

/** The pages that work without a signal, by the copy that opens them. */
export const PAGES = ['/', '/plan', '/go', '/offline', '/offline/no-signal'] as const;
export const NO_SIGNAL = '/offline/no-signal';

/** The kept page that opens this address, or null when the address needs the server. */
export function pageFor(pathname: string): string | null {
  const path = pathname.length > 1 ? pathname.replace(/\/$/, '') : pathname;
  if (path === '/' || /^\/(place|station)\/[^/]+$/.test(path)) return '/';
  return path === '/plan' || path === '/go' || path === '/offline' ? path : null;
}

/**
 * Files of this site that hold nothing about a person. Only these, the pages above (fetched without cookies) and the
 * public map data are ever stored; everything else is always asked from the server.
 */
export function isPublicFile(pathname: string): boolean {
  return /^\/(app|css|js|lib|fonts|icons|images)\/.+\.[a-z0-9]+$/.test(pathname) || /^\/favicon\.(svg|ico)$/.test(pathname);
}

/** Published map data sits in a folder named after its version and never changes there. */
export const neverChanges = (dataPath: string) => /^data\/v\d+\//.test(dataPath);

/** The files a page needs, from its HTML: styles, scripts, fonts and pictures of this site. */
export function filesIn(html: string): string[] {
  const found = [...html.matchAll(/\b(?:href|src)="(\/[^"#\s]+)/g)].map((hit) => hit[1]!.replaceAll('&amp;', '&'));
  return [...new Set(found)].filter((file) => isPublicFile(file.split('?')[0]!));
}

/** The fonts and pictures a style sheet names, as addresses. */
export function filesInCss(css: string, sheet: string): string[] {
  const found = [...css.matchAll(/url\(\s*["']?([^"')\s]+)["']?\s*\)/g)].map((hit) => hit[1]!).filter((url) => !/^(data:|#)/.test(url));
  return [...new Set(found.map((url) => new URL(url, sheet)).filter((url) => url.origin === new URL(sheet).origin && isPublicFile(url.pathname)).map((url) => url.pathname + url.search))];
}

/** The other scripts a module brings in, as addresses. */
export function filesInScript(script: string, address: string): string[] {
  const found = [...script.matchAll(/\b(?:from\s*|import\s*\(\s*|import\s+)["'](\.{1,2}\/[^"']+)["']/g)].map((hit) => new URL(hit[1]!, address).pathname);
  return [...new Set(found)].filter(isPublicFile);
}

/** True when a file's address changes with its content, so the kept file is always the right one. */
export const hasFixedContent = (url: URL) => url.searchParams.has('v') || url.pathname.startsWith('/app/');

const CONTEXT = /(<script type="application\/json" id="landas-context">)([\s\S]*?)(<\/script>)/;

/**
 * The copy of a page that is safe to keep on a shared device. It must come from a request without cookies; a page that
 * names an account is refused. Form tokens are taken out, since they would not work later.
 */
export function neutralPage(html: string, language: 'en' | 'fil'): string {
  if (!/<html[^>]*\sdata-account=""/.test(html)) throw new Error('not a page without an account');
  const kept = html
    .replace(/\sdata-account=""/, ' data-kept-page')
    .replace(/<input[^>]*name="__RequestVerificationToken"[^>]*>/g, '');
  return kept.replace(CONTEXT, (_, open: string, json: string, close: string) => {
    if ((JSON.parse(json) as { user?: unknown }).user) throw new Error('not a page without an account');
    return open + JSON.stringify({ kept: true, language }) + close;
  });
}

/**
 * Screens that open the same after a reload. Everything else may hold something a reload would lose: a walk, a planned
 * route, a form, a download.
 */
const SAME_AFTER_RELOAD = [/^\/$/, /^\/(place|station)\/[^/]+$/, /^\/(saved|help|you|needs|privacy|safety)$/, /^\/about\/[a-z]+$/, /^\/offline\/no-signal$/];

export function canReload(pathname: string): boolean {
  const path = pathname.length > 1 ? pathname.replace(/\/$/, '') : pathname;
  return SAME_AFTER_RELOAD.some((screen) => screen.test(path));
}

/** A new version waits while any open tab could lose something. */
export const mayTakeOver = (openPaths: readonly string[]) => openPaths.every(canReload);
