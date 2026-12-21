import { expect, test } from 'vitest';
import { loader } from './PlanPage';
import { trip } from './trip';

const open = (query: string) => loader({ request: new Request(`https://landas.test/plan${query}`) } as Parameters<typeof loader>[0]);

test('a link to the planner sets its goal and leaves a plain address', () => {
  const answer = open('?to=saved-1&name=Bahay&kind=pin&at=14.57640,120.98400&area=Ermita');
  expect(answer?.headers.get('Location')).toBe('/plan');
  expect(trip.places.to).toMatchObject({ id: 'saved-1', name: 'Bahay', area: 'Ermita', lat: 14.5764, lon: 120.984 });
});

test('a link without a spot changes nothing', () => {
  trip.places = {};
  expect(open('?to=saved-1&name=Bahay')).toBeNull();
  expect(trip.places.to).toBeUndefined();
});
