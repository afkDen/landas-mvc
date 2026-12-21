/** The simple area a person draws: one ring of corners, read from and written as a GeoJSON Polygon. */
import { inPhilippines } from './part';

export type Corner = [lon: number, lat: number];

export const MIN_CORNERS = 3;
export const MAX_CORNERS = 60;

/** The corners of a stored area, without the repeated last one. Null when it is not one plain ring. */
export function readArea(json: string | null | undefined): Corner[] | null {
  if (!json) return null;
  try {
    const shape = JSON.parse(json) as { type?: string; coordinates?: Corner[][] };
    if (shape.type !== 'Polygon' || shape.coordinates?.length !== 1) return null;
    const ring = shape.coordinates[0]!.slice(0, -1).map(([lon, lat]): Corner => [lon, lat]);
    return ring.length >= MIN_CORNERS && ring.length <= MAX_CORNERS && ring.every(([lon, lat]) => inPhilippines({ lon, lat })) ? ring : null;
  } catch {
    return null;
  }
}

/** GeoJSON wants the ring closed and running against the clock. */
export function writeArea(corners: readonly Corner[]): string {
  const ring = corners.map(([lon, lat]): Corner => [Number(lon.toFixed(6)), Number(lat.toFixed(6))]);
  if (signedArea(ring) < 0) ring.reverse();
  return JSON.stringify({ type: 'Polygon', coordinates: [[...ring, ring[0]]] });
}

function signedArea(ring: readonly Corner[]): number {
  let sum = 0;
  ring.forEach(([x, y], i) => {
    const [nextX, nextY] = ring[(i + 1) % ring.length]!;
    sum += x * nextY - nextX * y;
  });
  return sum / 2;
}

export function squareKm(ring: readonly Corner[]): number {
  if (ring.length < MIN_CORNERS) return 0;
  const middle = ring.reduce((sum, [, lat]) => sum + lat, 0) / ring.length;
  return Math.abs(signedArea(ring)) * 111.32 * Math.cos((middle * Math.PI) / 180) * 110.574;
}

const side = (a: Corner, b: Corner, c: Corner) => Math.sign((b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0]));

/** True when two edges that are not neighbours cross. */
export function edgesCross(ring: readonly Corner[]): boolean {
  const n = ring.length;
  for (let i = 0; i < n; i++) {
    for (let j = i + 2; j < n; j++) {
      if (i === 0 && j === n - 1) continue;
      const [a, b, c, d] = [ring[i]!, ring[(i + 1) % n]!, ring[j]!, ring[(j + 1) % n]!];
      if (side(a, b, c) !== side(a, b, d) && side(c, d, a) !== side(c, d, b)) return true;
    }
  }
  return false;
}

/** What is still wrong with a drawing, or null when it can be saved. */
export function problemWith(ring: readonly Corner[], maxKm2: number): 'few' | 'crossed' | 'large' | null {
  if (ring.length < MIN_CORNERS) return 'few';
  // Edges that cross can cancel each other's size out, so look at them first.
  if (edgesCross(ring)) return 'crossed';
  if (squareKm(ring) === 0) return 'few';
  return squareKm(ring) > maxKm2 ? 'large' : null;
}

/** A box from its four edges, for a page where no map can be shown. Null when the edges make no box. */
export function box(north: number, south: number, east: number, west: number): Corner[] | null {
  if (!(north > south && east > west)) return null;
  const ring: Corner[] = [[west, south], [east, south], [east, north], [west, north]];
  return ring.every(([lon, lat]) => inPhilippines({ lon, lat })) ? ring : null;
}
