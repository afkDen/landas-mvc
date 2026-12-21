/**
 * Problems pinned while walking, kept on this device until the walker finishes each one as a report. Nothing is sent
 * from here: a pin only opens the report page at its spot.
 */
export interface Pin {
  id: string;
  lon: number;
  lat: number;
  at: number;
}

const KEY = 'landas.pins.v1';
const KEEP_MS = 7 * 86_400_000;
const MAX = 20;

export function readPins(now = Date.now()): Pin[] {
  try {
    const raw = JSON.parse(localStorage.getItem(KEY) ?? '[]') as unknown;
    if (!Array.isArray(raw)) return [];
    return (raw as Pin[]).filter((p) => typeof p?.id === 'string' && Number.isFinite(p.lon) && Number.isFinite(p.lat) && now - p.at < KEEP_MS);
  } catch {
    return [];
  }
}

/** Throws when the device refuses to store it, so the walker is told. */
export function addPin(spot: { lon: number; lat: number }, now = Date.now()): Pin {
  const pin: Pin = { id: crypto.randomUUID(), lon: spot.lon, lat: spot.lat, at: now };
  localStorage.setItem(KEY, JSON.stringify([...readPins(now), pin].slice(-MAX)));
  return pin;
}

export function dropPin(id: string): void {
  try {
    localStorage.setItem(KEY, JSON.stringify(readPins().filter((p) => p.id !== id)));
  } catch {
    /* storage blocked: the pin was never kept */
  }
}
