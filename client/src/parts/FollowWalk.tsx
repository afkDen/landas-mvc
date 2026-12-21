import { Marker, type Map as MapLibreMap } from 'maplibre-gl';
import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { m } from '../i18n';
import { prefersReducedMotion } from '../map/motion';
import { boundsOf, useMarks } from './marks';
import { PartMap } from './PartMap';
import type { PartProps, Spot } from './part';

/** What wwwroot/js/hatid/picture.js hands over. The walk was opened in this browser; the server never sees it. */
interface Walk {
  line: Array<[number, number]>;
  at: Spot | null;
  names: { start: string; to: string; walker: string };
  label: string;
}
type WalkHost = HTMLElement & { walk?: Walk };

/** The same mark as beside the words and on the drawing (wwwroot/css/hatid.css): its own shape and its own name. */
function pin(kind: 'start' | 'goal' | 'you', name: string): HTMLElement {
  const element = document.createElement('div');
  element.className = 'hatid-pin';
  element.dataset.kind = kind;
  const shape = document.createElement('span');
  shape.className = 'hatid-mark';
  shape.dataset.kind = kind;
  const label = document.createElement('span');
  label.className = 'hatid-pin-label';
  label.textContent = name;
  element.append(shape, label);
  return element;
}

/**
 * A shared walk on the street map. The page draws a plain picture first; this covers it once the map is there, and
 * leaves it alone when no map can be had.
 */
export default function FollowWalk({ host }: PartProps) {
  const [walk, setWalk] = useState<Walk | null>((host as WalkHost).walk ?? null);
  const [map, setMap] = useState<MapLibreMap | null>(null);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    const hear = () => setWalk((host as WalkHost).walk ?? null);
    host.addEventListener('hatid:walk', hear);
    return () => host.removeEventListener('hatid:walk', hear);
  }, [host]);

  const line = walk?.line;
  const way = useMemo<GeoJSON.FeatureCollection | null>(() => line ? {
    type: 'FeatureCollection',
    features: [{ type: 'Feature', properties: { tone: 'plain', on: true }, geometry: { type: 'LineString', coordinates: line } }],
  } : null, [line]);
  useMarks(map, 'hatid', way);

  const showWhole = useCallback((animate = !prefersReducedMotion()) => {
    const bounds = way && boundsOf(way);
    if (map && bounds) map.fitBounds(bounds, { padding: { top: 72, bottom: 72, left: 64, right: 88 }, maxZoom: 17, animate, duration: 500 });
  }, [map, way]);
  useEffect(() => showWhole(false), [showWhole]);

  const names = walk?.names;
  const [start, goal] = [line?.[0], line?.at(-1)];
  useEffect(() => {
    if (!map || !start || !goal || !names) return;
    const marks = [
      new Marker({ element: pin('start', names.start) }).setLngLat(start).addTo(map),
      new Marker({ element: pin('goal', names.to) }).setLngLat(goal).addTo(map),
    ];
    return () => marks.forEach((mark) => mark.remove());
  }, [map, start, goal, names]);

  // The walker's mark follows each update. The map moves only when the mark would leave the picture.
  const you = useRef<Marker | null>(null);
  const at = walk?.at;
  useEffect(() => {
    if (!map || !at || !names) return;
    you.current ??= new Marker({ element: pin('you', names.walker) }).setLngLat(at).addTo(map);
    you.current.setLngLat(at);
    const { x, y } = map.project(at);
    const { clientWidth, clientHeight } = map.getContainer();
    if (x < 40 || y < 40 || x > clientWidth - 40 || y > clientHeight - 40) map.easeTo({ center: at, animate: !prefersReducedMotion() });
  }, [map, at, names]);
  useEffect(() => () => {
    you.current?.remove();
    you.current = null;
  }, [map]);

  if (!walk || !start || failed) return null;
  return (
    <div className="part" data-fill>
      <PartMap center={{ lon: start[0], lat: start[1] }} zoom={15} label={walk.label} onMap={setMap} onFail={() => setFailed(true)}>
        {map && <button type="button" className="ls-btn ls-btn-secondary part-all" onClick={() => showWhole()}>{m.share_hatid_whole()}</button>}
      </PartMap>
    </div>
  );
}
