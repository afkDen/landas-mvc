import { describe, expect, test } from 'vitest';
import type { KnownReport } from '../modes/reports';
import type { Hazard } from '../reports/rules';
import { BASE_PROFILES } from './profiles';
import { aheadSentence, reportSentence, routeReportWarnings, streetAt } from './report-words';
import type { RouteStep } from './types';

function step(name: string | null, startIndex: number): RouteStep {
  return {
    segment: { way: startIndex + 1, seq: 0 },
    name,
    kind: 'sidewalk',
    lengthM: 50,
    startIndex,
    issues: [],
  };
}

function report(id: string, hazard: Hazard, lon: number, lat: number, confirmed = true): KnownReport {
  return { id, hazard, lasting: false, confirmed, lon, lat, seenAt: Date.now() };
}

const route = {
  geometry: [
    [120.9800, 14.5800] as [number, number],
    [120.9805, 14.5800] as [number, number],
    [120.9810, 14.5800] as [number, number],
    [120.9815, 14.5800] as [number, number],
    [120.9820, 14.5800] as [number, number],
  ],
  steps: [
    step('Taft Avenue', 0),
    step(null, 2),
    step('Pedro Gil Street', 3),
  ],
};

describe('streetAt', () => {
  test('returns the street of the last step starting at or before the geometry index', () => {
    expect(streetAt(route, 0)).toBe('Taft Avenue');
    expect(streetAt(route, 1)).toBe('Taft Avenue');
    expect(streetAt(route, 2)).toBeNull();
    expect(streetAt(route, 3)).toBe('Pedro Gil Street');
    expect(streetAt(route, 4)).toBe('Pedro Gil Street');
  });

  test('returns null when no step starts at or before the index', () => {
    expect(streetAt({ steps: [step('Taft Avenue', 2)] }, 0)).toBeNull();
  });
});

describe('reportSentence and aheadSentence', () => {
  test('names the street when known and omits it when unnamed', () => {
    const rep = report('r1', 'blocked_sidewalk', 120.9805, 14.5800);
    const named = reportSentence(route, { report: rep, index: 1, atM: 50, effect: 'warn' });
    const unnamed = reportSentence(route, { report: rep, index: 2, atM: 100, effect: 'warn' });
    expect(named).toContain('Taft Avenue');
    expect(unnamed).not.toContain('Taft Avenue');
    expect(unnamed).not.toContain('Pedro Gil Street');
  });

  test('returns a distinct non-empty guidance warning for each hazard kind', () => {
    const hazards: Hazard[] = ['blocked_sidewalk', 'broken_surface', 'no_curb_ramp', 'flooding', 'construction', 'light_out'];
    const sentences = hazards.map((h) => aheadSentence(h));
    for (const s of sentences) expect(s.length).toBeGreaterThan(0);
    expect(new Set(sentences).size).toBe(hazards.length);
  });
});

describe('routeReportWarnings', () => {
  test('orders warnings along the walk and deduplicates repeated hazards on the same street', () => {
    const reports = [
      report('r-later', 'flooding', 120.9820, 14.5800),
      report('r-taft-1', 'blocked_sidewalk', 120.9800, 14.5800),
      report('r-taft-dup', 'blocked_sidewalk', 120.9805, 14.5800),
      report('r-taft-other', 'broken_surface', 120.9805, 14.5800),
      report('r-pedro', 'blocked_sidewalk', 120.9817, 14.5800),
    ];
    const warnings = routeReportWarnings(route, reports, BASE_PROFILES.standard);
    expect(warnings).toHaveLength(4);
    expect(warnings[0]).toContain('Taft Avenue');
    expect(warnings[1]).toContain('Taft Avenue');
    expect(warnings[2]).toContain('Pedro Gil Street');
    expect(warnings[3]).toContain('Pedro Gil Street');
    expect(new Set(warnings).size).toBe(4);
  });

  test('omits hazards that do not affect the active profile', () => {
    const curbReport = [report('r-curb', 'no_curb_ramp', 120.9800, 14.5800)];
    expect(routeReportWarnings(route, curbReport, BASE_PROFILES.standard)).toEqual([]);
    expect(routeReportWarnings(route, curbReport, BASE_PROFILES.wheelchair)).toHaveLength(1);
  });

  test('attributes boundary, start, end, and duplicate-vertex reports to the right street', () => {
    const atBoundary = routeReportWarnings(route, [report('r-edge', 'blocked_sidewalk', 120.9815, 14.5800)], BASE_PROFILES.standard);
    expect(atBoundary[0]).toContain('Pedro Gil Street');

    const atStart = routeReportWarnings(route, [report('r-start', 'blocked_sidewalk', 120.9800, 14.5800)], BASE_PROFILES.standard);
    expect(atStart[0]).toContain('Taft Avenue');

    const atEnd = routeReportWarnings(route, [report('r-end', 'blocked_sidewalk', 120.9820, 14.5800)], BASE_PROFILES.standard);
    expect(atEnd[0]).toContain('Pedro Gil Street');

    const withDup = {
      geometry: [
        [120.9800, 14.5800] as [number, number],
        [120.9800, 14.5800] as [number, number],
        [120.9805, 14.5800] as [number, number],
        [120.9810, 14.5800] as [number, number],
      ],
      steps: [step('Taft Avenue', 0), step('Pedro Gil Street', 2)],
    };
    const dupBoundary = routeReportWarnings(withDup, [report('r-dup', 'blocked_sidewalk', 120.9805, 14.5800)], BASE_PROFILES.standard);
    expect(dupBoundary[0]).toContain('Pedro Gil Street');
  });
});
