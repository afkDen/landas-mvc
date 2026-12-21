import type { Map as MapLibreMap, MapMouseEvent } from 'maplibre-gl';
import { useCallback, useEffect, useId, useRef, useState } from 'react';
import { m } from '../i18n';
import { streetNear } from '../map/inspect-map';
import { prefersReducedMotion } from '../map/motion';
import { START } from '../map/start';
import { askHere, useHere } from '../places/here';
import { Disclosure } from '../ui/Disclosure';
import { Icon } from '../ui/Icon';
import { NoMap, PartMap } from './PartMap';
import { field, fill, inPhilippines, readSpot, spotInHash, spotProp, type PartProps, type Spot } from './part';

/**
 * Chooses one spot and writes it into the form's hidden fields. The pin stays in the middle and the map moves under it,
 * so a tap, a drag, the arrow keys and "Use my location" all do the same thing. Nothing leaves the device until the
 * form is sent.
 */
export default function PickSpot({ props, host }: PartProps) {
  const [inputs] = useState(() => ({ lat: field(host, props.lat), lng: field(host, props.lng), street: field(host, props.street) }));
  const [first] = useState(() => readSpot(inputs.lat?.value, inputs.lng?.value) ?? spotInHash(window.location.hash));
  const [center] = useState(() => first ?? spotProp(props.near) ?? START);
  const [spot, setSpot] = useState<Spot | null>(first);
  const [street, setStreet] = useState(inputs.street?.value ?? '');
  const [map, setMap] = useState<MapLibreMap | null>(null);
  const [noMap, setNoMap] = useState(false);
  const outside = spot !== null && !inPhilippines(spot);
  const here = useHere();
  /** The person has moved the map or tapped it. Before that, the middle of the map is not their choice. */
  const chosen = useRef(first !== null);

  useEffect(() => {
    const good = spot && !outside ? spot : null;
    fill(inputs.lat, good ? good.lat.toFixed(6) : '');
    fill(inputs.lng, good ? good.lon.toFixed(6) : '');
    fill(inputs.street, good ? street : '');
  }, [inputs, spot, outside, street]);

  const goTo = useCallback((next: Spot) => {
    chosen.current = true;
    setSpot(next);
    map?.easeTo({ center: [next.lon, next.lat], zoom: Math.max(map.getZoom(), 17), duration: prefersReducedMotion() ? 0 : 300 });
  }, [map]);

  useEffect(() => {
    if (!map) return;
    const choose = () => {
      chosen.current = true;
    };
    const onClick = (event: MapMouseEvent) => {
      choose();
      map.easeTo({ center: event.lngLat, duration: prefersReducedMotion() ? 0 : 200 });
    };
    const onKey = (event: KeyboardEvent) => {
      if (event.key.startsWith('Arrow')) choose();
    };
    const settle = () => {
      if (!chosen.current) return;
      const { lng, lat } = map.getCenter();
      setSpot({ lon: lng, lat });
    };
    const nameStreet = () => {
      if (chosen.current) setStreet(streetNear(map, map.project(map.getCenter())) ?? '');
    };
    // Before the map's own key handler, which moves it and settles at once.
    window.addEventListener('keydown', onKey, true);
    map.on('click', onClick);
    map.on('dragstart', choose);
    map.on('moveend', settle);
    map.on('idle', nameStreet);
    return () => {
      window.removeEventListener('keydown', onKey, true);
      map.off('click', onClick);
      map.off('dragstart', choose);
      map.off('moveend', settle);
      map.off('idle', nameStreet);
    };
  }, [map]);

  const locate = async () => {
    const at = await askHere();
    if (at) goTo(at);
  };

  const state = outside ? m.part_pick_outside() : !spot ? m.part_pick_none() : street ? m.part_pick_near({ street }) : m.part_pick_done();
  return (
    <div className="part">
      {noMap ? <NoMap onRetry={() => setNoMap(false)}>{m.part_nomap_pick()}</NoMap> : (
        <>
          <p className="ls-sub">{m.part_pick_hint()}</p>
          <PartMap center={center} zoom={first ? 17.5 : 16} label={m.part_pick_map()} onMap={setMap} onFail={() => setNoMap(true)}>
            <span className="part-pin" data-chosen={!!spot && !outside} aria-hidden="true" />
          </PartMap>
        </>
      )}
      <div className="part-bar">
        <p className="part-state" role="status" data-state={outside ? 'problem' : spot ? 'ok' : 'none'}>
          <Icon name={outside ? 'state-problem' : spot ? 'state-ok' : 'state-unknown'} weight="bold" />
          {state}
        </p>
        <button type="button" className="ls-btn ls-btn-secondary" aria-disabled={here.state === 'finding'} onClick={() => void locate()}>
          <Icon name="locate" />
          {here.state === 'finding' ? m.part_pick_finding() : m.part_pick_here()}
        </button>
      </div>
      {here.state === 'off' && <p role="status">{m.part_pick_off()}</p>}
      {noMap ? <Numbers onUse={goTo} /> : <Disclosure label={m.part_type_open()}><Numbers onUse={goTo} /></Disclosure>}
    </div>
  );
}

/** The same choice typed as two numbers, for people who have them and for pages where no map can be shown. */
function Numbers({ onUse }: { onUse: (spot: Spot) => void }) {
  const [lat, setLat] = useState('');
  const [lng, setLng] = useState('');
  const [bad, setBad] = useState(false);
  const id = useId();
  const submit = () => {
    const spot = readSpot(lat, lng);
    setBad(!spot);
    if (spot) onUse(spot);
  };
  // Enter in these boxes uses the numbers instead of sending the page's form.
  const onKeyDown = (event: React.KeyboardEvent) => {
    if (event.key !== 'Enter' || !(event.target instanceof HTMLInputElement)) return;
    event.preventDefault();
    submit();
  };
  const box = (label: string, value: string, set: (value: string) => void) => (
    <label className="part-number">
      {label}
      <input className="form-control" inputMode="decimal" autoComplete="off" value={value} aria-invalid={bad} aria-describedby={bad ? id : undefined}
        onChange={(e) => set(e.target.value)} onKeyDown={onKeyDown} />
    </label>
  );
  return (
    <div className="part-numbers">
      {box(m.part_lat(), lat, setLat)}
      {box(m.part_lng(), lng, setLng)}
      <button type="button" className="ls-btn ls-btn-secondary" onClick={submit}>{m.part_type_use()}</button>
      {bad && <p className="part-problem" id={id} role="alert">{m.part_type_bad()}</p>}
    </div>
  );
}
