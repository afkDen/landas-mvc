import { expect, test } from 'vitest';
import { readContext } from './context';

const own = {
  id: 'custom:1', name: 'My chair', base: 'wheelchair', missingData: 'cautious',
  limits: { maxInclinePermille: 60, minWidthCm: 90, maxKerbMm: 20, stairsAllowed: false, speedMps: 0.9 },
};
const needs = { base: 'wheelchair', own };

test('reads what the page says about this visit', () => {
  const context = readContext(JSON.stringify({ user: { name: 'ana' }, language: 'fil', theme: 'dark', needs, savedPlaces: [], antiforgeryToken: 'abc' }));
  expect(context).toEqual({ user: { name: 'ana' }, language: 'fil', theme: 'dark', needs, savedPlaces: [], antiforgeryToken: 'abc' });
});

test('drops anything it cannot trust instead of breaking the map', () => {
  const context = readContext(JSON.stringify({
    language: 'xx', theme: 'pink', savedPlaces: [{ id: 'a', name: 'No position' }],
  }));
  expect(context).toMatchObject({ user: null, language: null, theme: null, needs: null, savedPlaces: [], antiforgeryToken: '' });
  expect(readContext('{not json')).toMatchObject({ user: null });
  expect(readContext(null)).toMatchObject({ user: null });
});
