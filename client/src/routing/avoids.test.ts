import { afterEach, describe, expect, test, vi } from 'vitest';
import { avoidStorageKey, personalAvoids } from './avoids';

function stubStorage(getItem: (key: string) => string | null) {
  vi.stubGlobal('localStorage', { getItem });
}

afterEach(() => vi.unstubAllGlobals());

describe('avoidStorageKey', () => {
  test('namespaces avoided segments under landas:plan:avoid:', () => {
    expect(avoidStorageKey('trip-1')).toBe('landas:plan:avoid:trip-1');
  });
});

describe('personalAvoids', () => {
  test('returns only entries with safe integer way and seq values', () => {
    stubStorage(() => JSON.stringify([
      { way: 101, seq: 0 },
      { way: 202, seq: 3 },
      { way: 1.5, seq: 0 },
      { way: '101', seq: 0 },
      { way: Number.MAX_SAFE_INTEGER + 1, seq: 0 },
      { way: 303 },
      null,
    ]));
    expect(personalAvoids('trip-1')).toEqual([
      { way: 101, seq: 0 },
      { way: 202, seq: 3 },
    ]);
  });

  test('returns an empty list when storage is empty, malformed, or non-array', () => {
    stubStorage(() => null);
    expect(personalAvoids('missing')).toEqual([]);

    stubStorage(() => '{not json');
    expect(personalAvoids('bad')).toEqual([]);

    stubStorage(() => JSON.stringify({ way: 1, seq: 0 }));
    expect(personalAvoids('obj')).toEqual([]);
  });

  test('returns an empty list when localStorage throws', () => {
    vi.stubGlobal('localStorage', {
      getItem: () => {
        throw new Error('storage disabled');
      },
    });
    expect(personalAvoids('blocked')).toEqual([]);
  });
});
