/** The kinds of problem a person can report, and how long each stays live. */

export const HAZARDS = [
  'blocked_sidewalk',
  'broken_surface',
  'no_curb_ramp',
  'flooding',
  'construction',
  'light_out',
] as const;
export type Hazard = (typeof HAZARDS)[number];
type TemporaryHazard = Exclude<Hazard, 'broken_surface' | 'no_curb_ramp'>;

/** How long a temporary problem stays live after it was seen, in hours. */
export const LIFESPAN_H: Readonly<Record<TemporaryHazard, number>> = {
  flooding: 3,
  blocked_sidewalk: 6,
  construction: 72,
  light_out: 24,
};

/** The server counts an answer only from within this distance of the reported place, in metres. */
export const PROXIMITY_M = 50;

export function isHazard(value: unknown): value is Hazard {
  return typeof value === 'string' && (HAZARDS as readonly string[]).includes(value);
}

/** Lasting conditions: they change the map only after someone else confirms them. */
export function isPermanent(hazard: Hazard): hazard is 'broken_surface' | 'no_curb_ramp' {
  return hazard === 'broken_surface' || hazard === 'no_curb_ramp';
}

/** Lifespan of a temporary problem in milliseconds (0 for lasting conditions). */
export function lifespanMs(hazard: Hazard): number {
  return isPermanent(hazard) ? 0 : LIFESPAN_H[hazard] * 3_600_000;
}
