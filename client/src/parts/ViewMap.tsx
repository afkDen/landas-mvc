import type { Map as MapLibreMap, MapMouseEvent } from 'maplibre-gl';
import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { api } from '../app/api';
import { useDisplay } from '../app/display';
import { m } from '../i18n';
import { useMapLayers } from '../map/layers';
import { prefersReducedMotion } from '../map/motion';
import { START } from '../map/start';
import { boundsOf, clearMarks, drawMarks, markLayers } from './marks';
import { NoMap, PartMap } from './PartMap';
import type { PartProps } from './part';

const LAYER = 'part-view';

/** One thing on the map. A point has `lat` and `lng`; a line or an area has a GeoJSON `geometry`. */
interface Item {
  id: string | number;
  tone?: 'plain' | 'warn' | 'ok';
  lat?: number;
  lng?: number;
  geometry?: GeoJSON.Geometry;
}

const isItem = (value: unknown): value is Item => {
  const item = value as Item | null;
  return !!item && (typeof item.id === 'string' || typeof item.id === 'number') && (!!item.geometry || (Number.isFinite(item.lat) && Number.isFinite(item.lng)));
};

const rowFor = (id: string) => document.querySelector<HTMLElement>(`[data-map-id="${CSS.escape(id)}"]`);

/**
 * A map to look at. Its things are also listed on the page: any element with `data-map-id="…"` belongs to the thing
 * with that id. Choosing one there shows it here, and tapping one here moves to its row, so the list alone is enough
 * for someone who does not use the map.
 */
export default function ViewMap({ props }: PartProps) {
  const [items, setItems] = useState<Item[]>(() => (Array.isArray(props.items) ? props.items.filter(isItem) : []));
  const [failed, setFailed] = useState(false);
  const [chosen, setChosen] = useState<string | null>(null);
  const [map, setMap] = useState<MapLibreMap | null>(null);
  const [noMap, setNoMap] = useState(false);
  const { resolved, highContrast } = useDisplay();
  const url = typeof props.url === 'string' ? props.url : null;

  useEffect(() => {
    if (!url) return;
    let live = true;
    api<{ items?: unknown[] }>('GET', url).then(
      (answer) => live && setItems((answer.items ?? []).filter(isItem)),
      () => live && setFailed(true),
    );
    return () => {
      live = false;
    };
  }, [url]);

  const data = useMemo<GeoJSON.FeatureCollection>(() => ({
    type: 'FeatureCollection',
    features: items.map((item) => ({
      type: 'Feature',
      properties: { id: String(item.id), tone: item.tone ?? 'plain', on: String(item.id) === chosen },
      geometry: item.geometry ?? { type: 'Point', coordinates: [item.lng!, item.lat!] },
    })),
  }), [items, chosen]);
  useMapLayers(LAYER, (live, before) => drawMarks(live, LAYER, data, before), (live) => clearMarks(live, LAYER), [data, resolved, highContrast]);

  const show = useCallback((id?: string, animate = !prefersReducedMotion()) => {
    const bounds = boundsOf({ type: 'FeatureCollection', features: data.features.filter((f) => !id || f.properties?.id === id) });
    if (map && bounds) map.fitBounds(bounds, { padding: 56, maxZoom: id ? 17.5 : 16.5, animate, duration: 500 });
  }, [map, data]);

  // Everything is in view once the map and its things are both here.
  const framed = useRef<MapLibreMap | null>(null);
  useEffect(() => {
    if (!map || !items.length || framed.current === map) return;
    framed.current = map;
    show(undefined, false);
  }, [map, items, show]);

  useEffect(() => {
    const onRow = (event: Event) => {
      const row = event.target instanceof Element ? event.target.closest<HTMLElement>('[data-map-id]') : null;
      if (!row) return;
      setChosen(row.dataset.mapId!);
      if (event.type === 'click') show(row.dataset.mapId);
    };
    document.addEventListener('click', onRow);
    document.addEventListener('focusin', onRow);
    return () => {
      document.removeEventListener('click', onRow);
      document.removeEventListener('focusin', onRow);
    };
  }, [show]);
  useEffect(() => {
    const row = chosen ? rowFor(chosen) : null;
    row?.classList.add('is-on');
    return () => row?.classList.remove('is-on');
  }, [chosen]);

  useEffect(() => {
    if (!map) return;
    const hit = (event: MapMouseEvent): string | undefined => {
      const layers = markLayers(LAYER).filter((id) => map.getLayer(id));
      const id: unknown = layers.length ? map.queryRenderedFeatures(event.point, { layers })[0]?.properties.id : undefined;
      return typeof id === 'string' ? id : undefined;
    };
    const onClick = (event: MapMouseEvent) => {
      const id = hit(event);
      if (!id) return;
      setChosen(id);
      const row = rowFor(id);
      row?.scrollIntoView({ block: 'nearest', behavior: prefersReducedMotion() ? 'auto' : 'smooth' });
      (row?.matches('a, button') ? row : row?.querySelector<HTMLElement>('a, button'))?.focus({ preventScroll: true });
    };
    const onHover = (event: MapMouseEvent) => {
      map.getCanvas().style.cursor = hit(event) ? 'pointer' : '';
    };
    map.on('click', onClick);
    map.on('mousemove', onHover);
    return () => {
      map.off('click', onClick);
      map.off('mousemove', onHover);
    };
  }, [map]);

  if (noMap) return <NoMap>{m.part_nomap_view()}</NoMap>;
  return (
    <div className="part" data-fill={props.fill === true || undefined}>
      <PartMap center={START} zoom={12} label={m.part_view_map()} onMap={setMap} onFail={() => setNoMap(true)}>
        {items.length > 1 && <button type="button" className="ls-btn ls-btn-secondary part-all" onClick={() => show()}>{m.part_view_all()}</button>}
      </PartMap>
      {failed && <p className="part-problem" role="alert">{m.part_view_failed()}</p>}
    </div>
  );
}
