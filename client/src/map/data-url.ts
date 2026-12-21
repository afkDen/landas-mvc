/** Where the server puts a copy of the map data that came with the app (Services/Map/LocalMapData.cs). */
export const LOCAL_DATA_PATH = '/map-data';

/** The part of a page used here, written out because the service worker reads this file too and has no page. */
interface Page {
  querySelector?(selector: string): unknown;
}

/** The page says so when the server has that copy. */
export function hasLocalData(page = (globalThis as { document?: Page }).document): boolean {
  return !!page?.querySelector?.(`meta[name="landas-map-data"][content="${LOCAL_DATA_PATH}"]`);
}

/**
 * Root of the map data: the copy on this server when there is one, else the published data from VITE_DATA_BASE_URL. When
 * that is empty the files are read from `/data` on this site.
 */
export function dataBaseUrl(
  env: string | undefined = import.meta.env.VITE_DATA_BASE_URL as string | undefined,
  origin = globalThis.location?.origin ?? 'http://localhost',
  local = hasLocalData(),
): string {
  const raw = local ? LOCAL_DATA_PATH : (env ?? '').trim() || '/data';
  return new URL(raw, `${origin}/`).href.replace(/\/+$/, '');
}

/** Absolute origin of the app's own static assets (glyphs, sprites, sounds). */
export function assetBaseUrl(origin = globalThis.location?.origin ?? 'http://localhost'): string {
  return `${origin.replace(/\/+$/, '')}/app`;
}
