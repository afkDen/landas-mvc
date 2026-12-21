import { beforeEach, expect, test } from 'vitest';
import { ACCOUNT_KEY, COPY_KEY, clearPrivate, settleAccount } from './private-data';

let kept: Map<string, string>;
const store = {
  get length() { return kept.size; },
  key: (i: number) => [...kept.keys()][i] ?? null,
  getItem: (key: string) => kept.get(key) ?? null,
  setItem: (key: string, value: string) => void kept.set(key, value),
  removeItem: (key: string) => void kept.delete(key),
};

beforeEach(() => {
  kept = new Map([
    ['landas:search:recent', '["Quiapo"]'], ['landas:plan:avoid:wheelchair', '[]'], ['landas.profile.active.v1', '{}'], ['landas.display.v1', '{}'], ['landas.lowdata.v1', '1'],
  ]);
});

test('what a visitor kept is still there after signing in', () => {
  expect(settleAccount(store, 'ana')).toBe(false);
  expect(kept.get(ACCOUNT_KEY)).toBe('ana');
  expect(kept.has('landas:search:recent')).toBe(true);
});

test('another account finds nothing of the one before', () => {
  settleAccount(store, 'ana');
  kept.set(COPY_KEY, '{"account":"ana"}');
  expect(settleAccount(store, 'ben')).toBe(true);
  expect([...kept.keys()].sort()).toEqual([ACCOUNT_KEY, 'landas.display.v1', 'landas.lowdata.v1']);
  expect(kept.get(ACCOUNT_KEY)).toBe('ben');
});

test('a page without an account after a session ended clears too', () => {
  settleAccount(store, 'ana');
  expect(settleAccount(store, '')).toBe(true);
  expect(kept.has(ACCOUNT_KEY)).toBe(false);
  expect(settleAccount(store, '')).toBe(false);
});

test('a shared walk waits for its walker, and nobody else finds it', () => {
  const share = 'landas-hatid-share-v1';
  settleAccount(store, 'ana');
  kept.set(share, '{}');
  settleAccount(store, ''); // the session ended
  expect(kept.has(share)).toBe(true);
  settleAccount(store, 'ana');
  expect(kept.has(share)).toBe(true);
  settleAccount(store, '');
  settleAccount(store, 'ben');
  expect(kept.has(share)).toBe(false);

  kept.set(share, '{}');
  clearPrivate(store); // signing out
  expect(kept.has(share)).toBe(false);
});

test('clearing keeps the look and other choices of the device', () => {
  clearPrivate(store);
  expect([...kept.keys()]).toEqual(['landas.display.v1', 'landas.lowdata.v1']);
});
