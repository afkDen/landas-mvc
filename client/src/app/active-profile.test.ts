import { afterEach, expect, test, vi } from 'vitest';

const own = {
  id: 'custom:1', name: 'My chair', base: 'wheelchair', missingData: 'cautious',
  limits: { maxInclinePermille: 60, minWidthCm: 90, maxKerbMm: 20, stairsAllowed: false, speedMps: 0.9 },
};

async function load(needs: unknown, device: unknown) {
  vi.resetModules();
  vi.stubGlobal('document', { getElementById: () => ({ textContent: JSON.stringify({ needs }) }) });
  vi.stubGlobal('localStorage', { getItem: () => (device ? JSON.stringify(device) : null) });
  return import('./active-profile');
}

afterEach(() => vi.unstubAllGlobals());

test('an account with its own limits plans with them', async () => {
  const needs = await load({ base: 'wheelchair', own }, { id: 'standard' });
  expect(needs.activeProfileName()).toBe('My chair');
  expect(needs.activeProfile().limits.maxInclinePermille.value).toBe(60);
});

test('an account on a ready-made set plans with that set, whatever the device kept', async () => {
  const needs = await load({ base: 'wheelchair', own: null }, { id: 'standard' });
  expect(needs.activeProfileName()).toBeUndefined();
  expect(needs.activeProfile().limits.stairsAllowed.value).toBe(false);
});

test('without an account the choice on the device counts', async () => {
  const needs = await load(null, { id: 'wheelchair' });
  expect(needs.activeProfile().limits.stairsAllowed.value).toBe(false);
});
