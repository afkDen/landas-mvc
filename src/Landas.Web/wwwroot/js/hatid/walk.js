// Sums about a walk. Points on a route are [longitude, latitude].

const STILL_FROM_MS = 2 * 60_000; // Crossings and red lights are shorter.
const STILL_WITHIN_M = 30;
const FIX_IS_OLD_MS = 60_000;

export function metersBetween(a, b) {
  const x = ((b.lon - a.lon) * Math.PI) / 180 * Math.cos((((a.lat + b.lat) / 2) * Math.PI) / 180);
  const y = ((b.lat - a.lat) * Math.PI) / 180;
  return Math.hypot(x, y) * 6_371_000;
}

const spot = ([lon, lat]) => ({ lon, lat });

// Meters still to go, from the point of the route nearest to the walker.
export function metersLeft(line, at) {
  const far = line.map((point) => metersBetween(spot(point), at));
  let left = 0;
  for (let i = far.indexOf(Math.min(...far)); i < line.length - 1; i++) left += metersBetween(spot(line[i]), spot(line[i + 1]));
  return left;
}

// At most 400 points, rounded to about a meter, so the first message stays small. Keeps both ends.
export function thin(line, most = 400) {
  const step = Math.max(1, (line.length - 1) / (most - 1));
  const count = Math.min(line.length, most);
  return Array.from({ length: count }, (_, i) => line[Math.round(i * step)].map((n) => Math.round(n * 1e5) / 1e5));
}

// How long the phone has stood still. Without a fresh position the answer is null, so lost GPS never looks like stopping.
export class Stillness {
  #from = null;
  #last = 0;

  add(fix) {
    this.#last = fix.t;
    if (!this.#from || metersBetween(this.#from, fix) > STILL_WITHIN_M) this.#from = fix;
  }

  seconds(now) {
    if (!this.#from || now - this.#last > FIX_IS_OLD_MS) return null;
    const still = now - this.#from.t;
    return still < STILL_FROM_MS ? 0 : Math.min(3600, Math.floor(still / 1000));
  }
}

// "now", "minutes" or "old".
export function howFresh(at, now) {
  const age = now - at;
  if (age < 2 * 60_000) return 'now';
  return age <= 5 * 60_000 ? 'minutes' : 'old';
}
