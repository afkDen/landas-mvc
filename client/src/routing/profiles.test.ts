import { describe, expect, test } from 'vitest';
import standards from '../profiles/standards.json';
import { BASE_PROFILES, makeProfile, profileKey } from './profiles';
import type { BaseProfileId, SourceRef } from './types';

function sourceExists(ref: SourceRef): boolean {
  const group = standards.standards[ref.standard as keyof typeof standards.standards];
  return !!group && ref.item in group.items;
}

describe('BASE_PROFILES', () => {
  const ids: BaseProfileId[] = ['wheelchair', 'cane_senior', 'blind_low_vision', 'ligtas_night', 'standard'];

  test('every base profile starts optimistic and points to valid standards entries', () => {
    for (const id of ids) {
      const p = BASE_PROFILES[id];
      expect(p.id).toBe(id);
      expect(p.base).toBe(id);
      expect(p.missingData).toBe('optimistic');
      for (const limit of Object.values(p.limits)) {
        expect(sourceExists(limit.source)).toBe(true);
      }
    }
  });

  test('wheelchair uses BP 344 (2024) width and curb limits and LANDAS slope default', () => {
    const { limits, safetyCritical, prefs } = BASE_PROFILES.wheelchair;
    expect(limits.minWidthCm).toEqual({ value: 90, source: { standard: 'bp344_2024', item: 'obstruction_clearance' } });
    expect(limits.maxKerbMm).toEqual({ value: 19, source: { standard: 'bp344_2024', item: 'dropped_curb_lip' } });
    expect(limits.maxInclinePermille).toEqual({ value: 83, source: { standard: 'landas', item: 'wheelchair_max_slope' } });
    expect(limits.stairsAllowed.value).toBe(false);
    expect(limits.speedMps.value).toBe(1.0);
    expect(safetyCritical).toEqual(['kerb']);
    expect(prefs.caresAboutKerbs).toBe(true);
  });

  test('other base profiles set no numeric hard limits and match documented speeds', () => {
    const expected: Record<Exclude<BaseProfileId, 'wheelchair'>, { speed: number; night: boolean; critical: string[] }> = {
      cane_senior: { speed: 0.9, night: false, critical: ['crossing'] },
      blind_low_vision: { speed: 1.0, night: false, critical: ['crossing'] },
      ligtas_night: { speed: 1.2, night: true, critical: [] },
      standard: { speed: 1.2, night: false, critical: [] },
    };
    for (const [id, want] of Object.entries(expected)) {
      const p = BASE_PROFILES[id as Exclude<BaseProfileId, 'wheelchair'>];
      expect(p.limits.maxInclinePermille.value).toBeNull();
      expect(p.limits.minWidthCm.value).toBeNull();
      expect(p.limits.maxKerbMm.value).toBeNull();
      expect(p.limits.stairsAllowed.value).toBe(true);
      expect(p.limits.speedMps.value).toBe(want.speed);
      expect(p.prefs.night).toBe(want.night);
      expect(p.safetyCritical).toEqual(want.critical);
    }
  });
});

describe('makeProfile', () => {
  test('clones the base profile without mutating it', () => {
    const before = structuredClone(BASE_PROFILES.wheelchair);
    const custom = makeProfile('wheelchair', { id: 'custom-wc', limits: { minWidthCm: 120 }, missingData: 'cautious' });
    custom.prefs.roadWeight = 99;
    expect(BASE_PROFILES.wheelchair).toEqual(before);
    expect(custom.id).toBe('custom-wc');
    expect(custom.missingData).toBe('cautious');
  });

  test('toggles caresAboutKerbs and kerb safety-critical check when maxKerbMm changes', () => {
    const noKerb = makeProfile('wheelchair', { limits: { maxKerbMm: null } });
    expect(noKerb.prefs.caresAboutKerbs).toBe(false);
    expect(noKerb.safetyCritical).not.toContain('kerb');

    const withKerb = makeProfile('standard', { limits: { maxKerbMm: 25 } });
    expect(withKerb.prefs.caresAboutKerbs).toBe(true);
    expect(withKerb.safetyCritical).toContain('kerb');
  });
});

describe('profileKey', () => {
  test('ignores display id and nameKey for identical routing configurations', () => {
    const a = makeProfile('standard', { id: 'one' });
    const b = makeProfile('standard', { id: 'two' });
    b.nameKey = 'profile_base_wheelchair_name';
    expect(profileKey(a)).toBe(profileKey(b));
  });

  test('changes when limits, missingData, safetyCritical, or prefs change', () => {
    const base = profileKey(BASE_PROFILES.wheelchair);
    expect(profileKey(makeProfile('wheelchair', { limits: { minWidthCm: 100 } }))).not.toBe(base);
    expect(profileKey(makeProfile('wheelchair', { missingData: 'cautious' }))).not.toBe(base);
    expect(profileKey(makeProfile('wheelchair', { limits: { maxKerbMm: null } }))).not.toBe(base);
    const tweakedPrefs = structuredClone(BASE_PROFILES.wheelchair);
    tweakedPrefs.prefs.night = true;
    expect(profileKey(tweakedPrefs)).not.toBe(base);
    expect(profileKey(BASE_PROFILES.standard)).not.toBe(base);
  });
});
