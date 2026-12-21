import type { LngLat, Map as MapLibreMap, MapLayerMouseEvent, MapLayerTouchEvent, MapMouseEvent } from 'maplibre-gl';
import { useCallback, useEffect, useId, useMemo, useState } from 'react';
import { useDisplay } from '../app/display';
import { m } from '../i18n';
import { useMapLayers } from '../map/layers';
import { prefersReducedMotion } from '../map/motion';
import { START } from '../map/start';
import { Icon } from '../ui/Icon';
import { ARROWS } from './keys';
import { boundsOf, clearMarks, drawMarks } from './marks';
import { NoMap, PartMap } from './PartMap';
import { field, fill, spotProp, type PartProps } from './part';
import { box, MAX_CORNERS, problemWith, readArea, squareKm, writeArea, type Corner } from './shape';

const LAYER = 'part-area';
const OUTLINE = 'part-outline';

const collection = (geometry: GeoJSON.Geometry, properties = {}): GeoJSON.FeatureCollection =>
  ({ type: 'FeatureCollection', features: [{ type: 'Feature', properties, geometry }] });

/**
 * Draws one simple area, corner by corner, and writes it into a hidden field as a GeoJSON Polygon. The field stays
 * empty until the drawing can be saved. Corners can be tapped and dragged, or placed at the cross in the middle and
 * moved from the list with the arrow keys.
 */
export default function DrawArea({ props, host }: PartProps) {
  const [input] = useState(() => field(host, props.input));
  const [first] = useState(() => readArea(input?.value) ?? []);
  const [outline] = useState(() => (props.outline && typeof props.outline === 'object' ? (props.outline as GeoJSON.Geometry) : null));
  const [steps, setSteps] = useState<Corner[][]>([first]);
  const [chosen, setChosen] = useState<number | null>(null);
  const [said, setSaid] = useState('');
  const [map, setMap] = useState<MapLibreMap | null>(null);
  const [noMap, setNoMap] = useState(false);
  const { resolved, highContrast } = useDisplay();
  const listId = useId();
  const corners = steps.at(-1)!;
  const problem = problemWith(corners, typeof props.maxKm2 === 'number' ? props.maxKm2 : 100);

  const change = useCallback((next: (now: Corner[]) => Corner[]) => setSteps((all) => [...all.slice(-30), next(all.at(-1)!)]), []);
  /** A corner being dragged changes the last step instead of adding one per pixel. */
  const slide = useCallback((index: number, to: Corner) => setSteps((all) => [...all.slice(0, -1), all.at(-1)!.map((c, i) => (i === index ? to : c))]), []);
  const add = useCallback((at: LngLat) => {
    if (corners.length >= MAX_CORNERS) return;
    change((now) => [...now, [at.lng, at.lat]]);
    setChosen(null);
    setSaid(m.part_area_placed({ number: corners.length + 1 }));
  }, [change, corners.length]);

  useEffect(() => fill(input, problem ? '' : writeArea(corners)), [input, corners, problem]);

  const drawing = useMemo<GeoJSON.FeatureCollection>(() => {
    const tone = problem === 'crossed' || problem === 'large' ? 'warn' : 'plain';
    const shape: GeoJSON.Geometry[] = corners.length > 2 ? [{ type: 'Polygon', coordinates: [[...corners, corners[0]!]] }]
      : corners.length === 2 ? [{ type: 'LineString', coordinates: corners }] : [];
    return {
      type: 'FeatureCollection',
      features: [
        ...shape.map((geometry) => ({ type: 'Feature' as const, properties: { tone }, geometry })),
        ...corners.map((at, index) => ({ type: 'Feature' as const, properties: { tone, index, on: index === chosen }, geometry: { type: 'Point' as const, coordinates: at } })),
      ],
    };
  }, [corners, chosen, problem]);
  useMapLayers(OUTLINE, (live, before) => {
    if (outline) drawMarks(live, OUTLINE, collection(outline, { tone: 'ok' }), before);
  }, (live) => clearMarks(live, OUTLINE), [resolved, highContrast]);
  useMapLayers(LAYER, (live, before) => drawMarks(live, LAYER, drawing, before), (live) => clearMarks(live, LAYER), [drawing, resolved, highContrast]);

  // The saved area, or the one the page names, is in view from the start.
  useEffect(() => {
    const geometry: GeoJSON.Geometry | null = first.length ? { type: 'MultiPoint', coordinates: first } : outline;
    const bounds = geometry && boundsOf(collection(geometry));
    if (map && bounds) map.fitBounds(bounds, { padding: 48, maxZoom: 17, animate: false });
  }, [map, first, outline]);

  useEffect(() => {
    if (!map) return;
    const point = `${LAYER}-point`;
    let held: number | null = null;
    const onClick = (event: MapMouseEvent) => {
      if (map.getLayer(point) && map.queryRenderedFeatures(event.point, { layers: [point] }).length) return;
      add(event.lngLat);
    };
    const onKey = (event: KeyboardEvent) => {
      if (event.key !== 'Enter' || event.target !== map.getCanvas()) return;
      event.preventDefault();
      add(map.getCenter());
    };
    const onMove = (event: { lngLat: LngLat }) => {
      if (held !== null) slide(held, [event.lngLat.lng, event.lngLat.lat]);
    };
    const release = () => {
      held = null;
      map.dragPan.enable();
    };
    const hold = (event: MapLayerMouseEvent | MapLayerTouchEvent) => {
      const index: unknown = event.features?.[0]?.properties.index;
      if (typeof index !== 'number') return;
      event.preventDefault();
      held = index;
      setChosen(index);
      change((now) => now);
      map.dragPan.disable();
    };
    const holder = map.getContainer();
    holder.addEventListener('keydown', onKey);
    map.on('click', onClick);
    map.on('mousedown', point, hold);
    map.on('touchstart', point, hold);
    map.on('mousemove', onMove);
    map.on('touchmove', onMove);
    map.on('mouseup', release);
    map.on('touchend', release);
    return () => {
      holder.removeEventListener('keydown', onKey);
      map.off('click', onClick);
      map.off('mousedown', point, hold);
      map.off('touchstart', point, hold);
      map.off('mousemove', onMove);
      map.off('touchmove', onMove);
      map.off('mouseup', release);
      map.off('touchend', release);
    };
  }, [map, add, change, slide]);

  const choose = (index: number) => {
    setChosen(index);
    map?.easeTo({ center: corners[index]!, duration: prefersReducedMotion() ? 0 : 200 });
  };
  const nudge = (index: number, event: React.KeyboardEvent) => {
    const by = ARROWS[event.key];
    if (!by || !map) return;
    event.preventDefault();
    const step = event.shiftKey ? 2 : 12;
    const at = map.project(corners[index]!);
    const to = map.unproject([at.x + by[0] * step, at.y + by[1] * step]);
    change((now) => now.map((c, i) => (i === index ? [to.lng, to.lat] : c)));
  };
  const remove = (index: number) => {
    setChosen(null);
    change((now) => now.filter((_, i) => i !== index));
  };

  const start = first[0] ? { lon: first[0][0], lat: first[0][1] } : (spotProp(props.near) ?? START);
  const wrong = problem === 'crossed' || problem === 'large';
  const hint = problem === 'crossed' ? m.part_area_crossed() : problem === 'large' ? m.part_area_large()
    : !corners.length ? m.part_area_hint_start() : problem ? m.part_area_hint_more() : m.part_area_hint_ready();
  if (noMap) return <div className="part"><NoMap>{m.part_nomap_area()}</NoMap><Edges ring={corners} onUse={(ring) => change(() => ring)} /></div>;
  return (
    <div className="part">
      <p className={wrong ? 'part-problem' : 'ls-sub'} role="status">{hint}</p>
      <PartMap center={start} zoom={15} label={m.part_area_map()} onMap={setMap} onFail={() => setNoMap(true)}>
        <span className="part-cross" aria-hidden="true" />
      </PartMap>
      <div className="part-bar">
        <button type="button" className="ls-btn ls-btn-secondary" onClick={() => map && add(map.getCenter())}>{m.part_area_add()}</button>
        <button type="button" className="ls-btn ls-btn-tonal" aria-disabled={steps.length < 2} onClick={() => setSteps((all) => (all.length > 1 ? all.slice(0, -1) : all))}>{m.part_area_undo()}</button>
        {corners.length > 0 && <button type="button" className="ls-link" onClick={() => change(() => [])}>{m.part_area_clear()}</button>}
        {!problem && <p className="part-state" data-state="ok"><Icon name="state-ok" weight="bold" />{m.part_area_size({ size: Number(squareKm(corners).toPrecision(2)) })}</p>}
      </div>
      <p className="visually-hidden" role="status">{said}</p>
      {corners.length > 0 && (
        <div role="group" aria-labelledby={listId}>
          <p className="part-corners-title"><span id={listId}>{m.part_area_corners()}</span> <span className="ls-sub">{m.part_area_move_help()}</span></p>
          <ul className="part-corners">
            {corners.map((_, index) => (
              <li key={index}>
                <button type="button" className={index === chosen ? 'ls-chip is-on' : 'ls-chip'} aria-pressed={index === chosen} onClick={() => choose(index)} onKeyDown={(e) => nudge(index, e)}>
                  {m.part_area_corner({ number: index + 1 })}
                </button>
                <button type="button" className="btn-icon-quiet" aria-label={m.part_area_remove({ number: index + 1 })} onClick={() => remove(index)}><Icon name="close" /></button>
              </li>
            ))}
          </ul>
        </div>
      )}
    </div>
  );
}

type Side = 'north' | 'south' | 'east' | 'west';

/** The same area as four numbers, for a page where no map can be shown. */
function Edges({ ring, onUse }: { ring: readonly Corner[]; onUse: (ring: Corner[]) => void }) {
  const [edges, setEdges] = useState<Record<Side, string>>(() => {
    const bounds = ring.length ? boundsOf(collection({ type: 'MultiPoint', coordinates: [...ring] })) : null;
    if (!bounds) return { north: '', south: '', east: '', west: '' };
    const [[west, south], [east, north]] = bounds;
    return { north: String(north), south: String(south), east: String(east), west: String(west) };
  });
  const [bad, setBad] = useState(false);
  const words: [Side, string][] = [['north', m.part_area_north()], ['south', m.part_area_south()], ['east', m.part_area_east()], ['west', m.part_area_west()]];
  const submit = () => {
    const number = (side: Side) => (edges[side].trim() ? Number(edges[side]) : Number.NaN);
    const next = box(number('north'), number('south'), number('east'), number('west'));
    setBad(!next);
    if (next) onUse(next);
  };
  return (
    <div className="part-numbers">
      {words.map(([side, label]) => (
        <label key={side} className="part-number">
          {label}
          <input className="form-control" inputMode="decimal" autoComplete="off" value={edges[side]} aria-invalid={bad} onChange={(e) => setEdges({ ...edges, [side]: e.target.value })} />
        </label>
      ))}
      <button type="button" className="ls-btn ls-btn-secondary" onClick={submit}>{m.part_area_use()}</button>
      {bad && <p className="part-problem" role="alert">{m.part_type_bad()}</p>}
    </div>
  );
}
