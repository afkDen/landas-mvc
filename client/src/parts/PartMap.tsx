import type { Map as MapLibreMap } from 'maplibre-gl';
import { useEffect, useState, type ReactNode } from 'react';
import { activeProfile } from '../app/active-profile';
import { m } from '../i18n';
import { prefersReducedMotion } from '../map/motion';
import { WalkMap } from '../routing/WalkMap';
import { Icon } from '../ui/Icon';
import type { Spot } from './part';
import { ARROWS } from './keys';
import './parts.css';

/**
 * The street map in a box on an ordinary page. The page keeps scrolling when the pointer passes over it, so the wheel
 * does not zoom; the buttons, two fingers and the plus and minus keys do. Shift with an arrow key moves it a little.
 */
export function PartMap({ center, zoom, label, onMap, onFail, children }: {
  center: Spot;
  zoom: number;
  label: string;
  onMap: (map: MapLibreMap | null) => void;
  onFail: () => void;
  children?: ReactNode;
}) {
  const [map, setMap] = useState<MapLibreMap | null>(null);
  useEffect(() => {
    if (!map) return;
    map.scrollZoom.disable();
    const nudge = (event: KeyboardEvent) => {
      const by = ARROWS[event.key];
      if (!by || !event.shiftKey || event.target !== map.getCanvas()) return;
      event.preventDefault();
      event.stopPropagation();
      map.panBy([by[0] * 8, by[1] * 8], { animate: false });
    };
    const box = map.getContainer();
    box.addEventListener('keydown', nudge, true);
    return () => box.removeEventListener('keydown', nudge, true);
  }, [map]);
  const zoomBy = (step: number) => map?.zoomTo(map.getZoom() + step, { animate: !prefersReducedMotion() });
  return (
    <div className="part-map">
      <WalkMap center={center} zoom={zoom} profile={activeProfile()} label={label} needed onFail={onFail}
        onMap={(next) => {
          setMap(next);
          onMap(next);
        }} />
      {children}
      {map && (
        <div className="part-zoom">
          <button type="button" className="ls-fab" aria-label={m.part_zoom_in()} onClick={() => zoomBy(1)}><span aria-hidden="true">+</span></button>
          <button type="button" className="ls-fab" aria-label={m.part_zoom_out()} onClick={() => zoomBy(-1)}><span aria-hidden="true">−</span></button>
        </div>
      )}
    </div>
  );
}

/** Shown in the map's place when it could not be loaded or drawn. */
export function NoMap({ onRetry, children }: { onRetry: () => void; children: ReactNode }) {
  return (
    <div className="ls-notice" role="status">
      <Icon name="map" />
      <div>
        <b>{m.part_nomap_title()}</b>
        <p>{children}</p>
        <button type="button" className="ls-btn ls-btn-secondary part-retry" onClick={onRetry}>{m.map_load_error_button()}</button>
      </div>
    </div>
  );
}
