import { expect, test } from 'vitest';
import { dataBaseUrl, hasLocalData } from './data-url';

test('the data root defaults to /data on the app origin', () => {
  expect(dataBaseUrl('', 'http://localhost:4173')).toBe('http://localhost:4173/data');
  expect(dataBaseUrl(' ', 'https://landas.example')).toBe('https://landas.example/data');
});

test('VITE_DATA_BASE_URL wins, without a trailing slash', () => {
  expect(dataBaseUrl('https://afkden.github.io/landas-data/v1/', 'http://localhost:4173')).toBe('https://afkden.github.io/landas-data/v1');
});

test('a copy on this server is used before the published data', () => {
  expect(dataBaseUrl('https://afkden.github.io/landas-mvc', 'http://localhost:5044', true)).toBe('http://localhost:5044/map-data');
  expect(hasLocalData({ querySelector: () => null })).toBe(false);
});
