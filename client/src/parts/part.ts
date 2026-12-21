/** What the three small map parts share: their page's props, and the form fields they fill in. */
import { PH_BOX } from '../modes/grid';

export interface PartProps {
  /** `data-props` of the host element, already read as JSON. */
  props: Record<string, unknown>;
  host: HTMLElement;
}

export interface Spot {
  lon: number;
  lat: number;
}

export const inPhilippines = ({ lon, lat }: Spot): boolean =>
  lat >= PH_BOX.south && lat <= PH_BOX.north && lon >= PH_BOX.west && lon <= PH_BOX.east;

/** Reads a spot from two texts, as typed or as a hidden field holds them. Null unless it is in the Philippines. */
export function readSpot(lat: string | null | undefined, lng: string | null | undefined): Spot | null {
  if (!lat?.trim() || !lng?.trim()) return null;
  const spot = { lat: Number(lat), lon: Number(lng) };
  return inPhilippines(spot) ? spot : null;
}

/** `{ "lat": 14.6, "lng": 120.98 }` from the page's props. */
export function spotProp(value: unknown): Spot | null {
  const at = value as { lat?: unknown; lng?: unknown } | null | undefined;
  return at ? readSpot(String(at.lat ?? ''), String(at.lng ?? '')) : null;
}

/** The spot a link carries after the "#" (`#lat=14.58&lng=120.98`). It stays in the browser. */
export function spotInHash(hash: string): Spot | null {
  const values = new URLSearchParams(hash.replace(/^#/, ''));
  return readSpot(values.get('lat'), values.get('lng'));
}

/** A form field by name: in the part's own form, or anywhere on the page when the part stands outside one. */
export function field(host: HTMLElement, name: unknown): HTMLInputElement | null {
  if (typeof name !== 'string' || !name) return null;
  return (host.closest('form') ?? document).querySelector<HTMLInputElement>(`[name="${CSS.escape(name)}"]`);
}

/** Fills a field and tells the page's own scripts, so its validation message goes away. */
export function fill(input: HTMLInputElement | null, value: string): void {
  if (!input || input.value === value) return;
  input.value = value;
  input.dispatchEvent(new Event('input', { bubbles: true }));
  input.dispatchEvent(new Event('change', { bubbles: true }));
}
