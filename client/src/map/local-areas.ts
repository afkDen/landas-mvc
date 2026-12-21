/** The places a smaller copy of the map data holds (`areas` in its latest.json). The published data holds the whole country. */
import { useEffect, useState } from 'react';
import { getAppLocale } from '../i18n/locale';
import { resolveDataSource, type DataSource } from './data-source';

export interface LocalAreas {
  areas: { name: string; bbox: [number, number, number, number] }[];
  /** Up to this zoom the copy has the whole country. */
  countryZoom: number;
}

export function localAreas(latest: unknown): LocalAreas | null {
  const { areas, country_zoom: countryZoom } = (latest ?? {}) as { areas?: LocalAreas['areas']; country_zoom?: number };
  return Array.isArray(areas) && areas.length ? { areas, countryZoom: countryZoom ?? 0 } : null;
}

export const holds = ({ areas }: LocalAreas, { lon, lat }: { lon: number; lat: number }): boolean =>
  areas.some(({ bbox: [w, s, e, n] }) => lon >= w && lon <= e && lat >= s && lat <= n);

/** "Metro Manila and Cebu City", in the language of the page. */
export const areaNames = ({ areas }: LocalAreas): string =>
  new Intl.ListFormat(getAppLocale() === 'fil' ? 'fil' : 'en', { type: 'conjunction' }).format(areas.map((area) => area.name));

export function useDataSource(): DataSource | null {
  const [source, setSource] = useState<DataSource | null>(null);
  useEffect(() => {
    let live = true;
    void resolveDataSource().then((found) => live && setSource(found));
    return () => {
      live = false;
    };
  }, []);
  return source;
}

/** Null when the map has every place. */
export function useLocalAreas(): LocalAreas | null {
  return localAreas(useDataSource()?.latest);
}
