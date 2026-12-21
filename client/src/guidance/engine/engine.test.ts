import { expect, test } from 'vitest';
import { createGuidance, updateGuidance } from './index';
import type { Route } from '../../routing/types';

const point = (east: number, north = 0): [number, number] => [121 + east / 107600, 14.6 + north / 111195];
function route(...geometry: Route['geometry']) {
  return { geometry, steps: [], points: [], distanceM: 100, durationS: 100 };
}
function fix(seconds: number, east: number, north = 0, accuracy = 4, speed: number | null = null) {
  const [longitude, latitude] = point(east, north);
  return { timestamp: seconds * 1000, coords: { longitude, latitude, accuracy, speed } };
}
const straight = route(point(0), point(200));


test('goes on from the last good reading through a poor one, and turns weak once that one is 15 seconds old', () => {
  let s = createGuidance(straight);
  // Nothing good yet: a poor reading is weak at once.
  expect(updateGuidance(s, fix(0, 0, 0, 30)).status).toBe('weak');
  for (const t of [1, 2]) s = updateGuidance(s, fix(t, t));
  const poor = updateGuidance(s, fix(3, 90, 40, 30));
  expect(poor).toMatchObject({ status: 'tracking', progressM: s.progressM, next: s.next, cue: null });
  expect(poor.internal.observed).toBe(2000);
  // A good reading taken just before the poor one still counts.
  expect(updateGuidance(poor, fix(2.5, 3)).progressM).toBeCloseTo(3, 0);
  expect(updateGuidance(poor, fix(16.9, 20, 0, 30)).status).toBe('tracking');
  const weak = updateGuidance(poor, fix(17, 20, 0, 30));
  expect(weak).toMatchObject({ status: 'weak', next: null });
  expect(updateGuidance(weak, fix(18, 18)).status).toBe('tracking');
});

test('names the barrier ahead once, when the map says what it is', () => {
  const walk = { ...straight, points: [{ index: 1, x: 0, y: 0, kind: 'barrier', barrier: 'gate' as const, issues: [] }] };
  const barriers = createGuidance(walk).internal.path.landmarks.filter((l) => l.kind === 'barrier');
  expect(barriers).toHaveLength(1);
  expect(barriers[0]).toMatchObject({ what: 'gate' });
});
