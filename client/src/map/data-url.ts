/** Root of the published map data, from VITE_DATA_BASE_URL. When that is empty the files are read from `/data` on this site. */
export function dataBaseUrl(env: string | undefined = import.meta.env.VITE_DATA_BASE_URL as string | undefined, origin = globalThis.location?.origin ?? 'http://localhost'): string {
  const raw = (env ?? '').trim() || '/data';
  return new URL(raw, `${origin}/`).href.replace(/\/+$/, '');
}

/** Absolute origin of the app's own static assets (glyphs, sprites, sounds). */
export function assetBaseUrl(origin = globalThis.location?.origin ?? 'http://localhost'): string {
  return `${origin.replace(/\/+$/, '')}/app`;
}
