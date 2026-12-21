/** Points, lines and areas drawn over the street map, in the colours of the page's theme. */
import type { ExpressionSpecification, GeoJSONSource, Map as MapLibreMap } from 'maplibre-gl';
import { useEffect, useRef } from 'react';
import { firstLabelLayer } from '../map/layers';
import { normaliseColor } from '../map/palette';

const token = (name: string) => normaliseColor(getComputedStyle(document.documentElement).getPropertyValue(`--${name}`).trim());

/** `tone` of a feature: `plain` (blue), `warn` (amber) or `ok` (green). `on` marks the chosen one. */
function drawMarks(map: MapLibreMap, id: string, data: GeoJSON.FeatureCollection): void {
  const before = firstLabelLayer(map);
  const tone = ['match', ['get', 'tone'], 'warn', token('luyang'), 'ok', token('jade'), token('tayum')] as ExpressionSpecification;
  const on = (yes: number, no: number) => ['case', ['boolean', ['get', 'on'], false], yes, no] as ExpressionSpecification;
  const round = { 'line-cap': 'round', 'line-join': 'round' } as const;
  map.addSource(id, { type: 'geojson', data });
  map.addLayer({ id: `${id}-fill`, type: 'fill', source: id, filter: ['==', ['geometry-type'], 'Polygon'], paint: { 'fill-color': tone, 'fill-opacity': on(0.32, 0.16) } }, before);
  map.addLayer({ id: `${id}-edge`, type: 'line', source: id, filter: ['!=', ['geometry-type'], 'Point'], layout: round, paint: { 'line-color': token('surface'), 'line-width': on(11, 8) } }, before);
  map.addLayer({ id: `${id}-line`, type: 'line', source: id, filter: ['!=', ['geometry-type'], 'Point'], layout: round, paint: { 'line-color': tone, 'line-width': on(7, 4) } }, before);
  map.addLayer({
    id: `${id}-point`, type: 'circle', source: id, filter: ['==', ['geometry-type'], 'Point'],
    paint: { 'circle-color': tone, 'circle-radius': on(13, 9), 'circle-stroke-color': token('surface'), 'circle-stroke-width': 3 },
  });
}

/** Everything that can be tapped, points first. */
export const markLayers = (id: string) => [`${id}-point`, `${id}-line`, `${id}-fill`];

/** The box around every coordinate, or null when there are none. */
export function boundsOf(data: GeoJSON.FeatureCollection): [[number, number], [number, number]] | null {
  let [west, south, east, north] = [Infinity, Infinity, -Infinity, -Infinity];
  const visit = (value: unknown): void => {
    if (!Array.isArray(value)) return;
    if (typeof value[0] === 'number') {
      const [lon, lat] = value as [number, number];
      [west, south, east, north] = [Math.min(west, lon), Math.min(south, lat), Math.max(east, lon), Math.max(north, lat)];
    } else value.forEach(visit);
  };
  for (const { geometry } of data.features) if ('coordinates' in geometry) visit(geometry.coordinates);
  return west === Infinity ? null : [[west, south], [east, north]];
}

/**
 * Keeps marks on one map. Every part draws on its own map, so a page may hold several. A change of theme replaces the
 * map's style and drops the marks, so they are put back once the map rests.
 */
export function useMarks(map: MapLibreMap | null, id: string, data: GeoJSON.FeatureCollection | null): void {
  const latest = useRef(data);
  useEffect(() => {
    latest.current = data;
    const source = map?.getSource<GeoJSONSource>(id);
    if (source && data) source.setData(data);
  }, [map, id, data]);
  useEffect(() => {
    if (!map) return;
    const put = () => {
      if (latest.current && !map.getSource(id)) drawMarks(map, id, latest.current);
    };
    if (map.isStyleLoaded()) put();
    map.on('idle', put);
    return () => void map.off('idle', put);
  }, [map, id]);
}
