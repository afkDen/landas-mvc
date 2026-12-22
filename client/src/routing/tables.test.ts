import { describe, expect, test } from 'vitest';
import { toE7 } from './geo';
import { Crossing, EdgeKind, INCLINE_UNKNOWN, KERB_HEIGHT_UNKNOWN, Tri, type AttrRecord } from './graph-format';
import { BASE_PROFILES } from './profiles';
import { AVOIDED, CLOSED, REPORTED, avoidKey, isCorner, tablesFor } from './tables';
import { TOUCH_PEDESTRIAN, TOUCH_ROAD, type LoadedTile } from './tiles';
import type { AvoidOverride } from './types';

const X0 = toE7(120.98);
const Y0 = toE7(14.58);

function attr(over: Partial<AttrRecord> = {}): AttrRecord {
  return {
    kind: EdgeKind.footway, surface: 0, smoothness: 0, kerb: 0, incline: INCLINE_UNKNOWN, widthCm: 0,
    kerbHeightMm: KERB_HEIGHT_UNKNOWN, steps: Tri.no, stepCount: 0, rampWheelchair: 0, handrail: 0, crossing: Crossing.none,
    crossingIsland: 0, tactile: 0, lit: 0, covered: 0, structure: 0, sidewalkLeft: 0, sidewalkRight: 0, elevator: 0,
    wheelchair: 0, conveying: 0, access: 0, barrier: 0, audibleSignal: 0, openingHours: null, provenance: 0,
    ...over,
  };
}

function makeTile(edgeAttr = attr(), kindMasks: number[] = [TOUCH_PEDESTRIAN | TOUCH_ROAD, 0]): LoadedTile {
  return {
    key: '12/3424/1880',
    slot: 0,
    used: 1,
    pins: 0,
    kindMask: new Uint8Array(kindMasks),
    g: {
      attrs: [edgeAttr],
      nodeX: new Int32Array([X0, X0 + 500]),
      nodeY: new Int32Array([Y0, Y0]),
      nodeAttr: new Int32Array([-1, -1]),
      internalCount: 2,
      edgeFrom: new Int32Array([0]),
      edgeTo: new Int32Array([1]),
      edgeAttr: new Uint32Array([0]),
      edgeWay: new Float64Array([101]),
      edgeSeq: new Uint32Array([0]),
      edgeShapeStart: new Uint32Array([0, 0]),
      shapeX: new Int32Array([]),
      shapeY: new Int32Array([]),
    },
  } as unknown as LoadedTile;
}

describe('avoidKey', () => {
  test('is order-independent and distinguishes every override kind', () => {
    const street: AvoidOverride = { type: 'street', way: 10 };
    const segment: AvoidOverride = { type: 'segment', way: 10, seq: 1 };
    const flood: AvoidOverride = { type: 'closure', cause: 'flood', x: X0, y: Y0, radiusM: 40 };
    const report: AvoidOverride = { type: 'closure', cause: 'report', hazard: 'blocked_sidewalk', x: X0, y: Y0, radiusM: 25 };
    const penalty: AvoidOverride = { type: 'penalty', cause: 'report', hazard: 'broken_surface', x: X0, y: Y0, radiusM: 20, extraM: 250 };
    const point: AvoidOverride = { type: 'point', x: X0, y: Y0 };

    expect(avoidKey([street, flood, point])).toBe(avoidKey([point, street, flood]));
    const keys = [street, segment, flood, report, penalty, point].map((item) => avoidKey([item]));
    expect(new Set(keys).size).toBe(6);
  });
});

describe('isCorner', () => {
  test('returns true only when both pedestrian and road touch bits are set', () => {
    const tile = makeTile(attr(), [TOUCH_PEDESTRIAN | TOUCH_ROAD, TOUCH_PEDESTRIAN, TOUCH_ROAD, 0]);
    expect(isCorner(tile, 0)).toBe(true);
    expect(isCorner(tile, 1)).toBe(false);
    expect(isCorner(tile, 2)).toBe(false);
    expect(isCorner(tile, 3)).toBe(false);
  });
});

describe('tablesFor', () => {
  test('caches per tile by profile and order-independent avoid key', () => {
    const tile = makeTile();
    const a: AvoidOverride = { type: 'street', way: 101 };
    const b: AvoidOverride = { type: 'point', x: X0, y: Y0 };

    const first = tablesFor(tile, BASE_PROFILES.standard, [a, b]);
    const reordered = tablesFor(tile, BASE_PROFILES.standard, [b, a]);
    const otherProfile = tablesFor(tile, BASE_PROFILES.wheelchair, [a, b]);
    const noAvoid = tablesFor(tile, BASE_PROFILES.standard, []);

    expect(reordered).toBe(first);
    expect(otherProfile).not.toBe(first);
    expect(noAvoid).not.toBe(first);
  });

  test('applies closure precedence: flood CLOSED > REPORTED > AVOIDED', () => {
    const tile = makeTile(attr({ kind: EdgeKind.steps, steps: Tri.yes }));
    const street: AvoidOverride = { type: 'street', way: 101 };
    const report: AvoidOverride = { type: 'closure', cause: 'report', hazard: 'blocked_sidewalk', x: X0 + 250, y: Y0, radiusM: 25 };
    const flood: AvoidOverride = { type: 'closure', cause: 'flood', x: X0 + 250, y: Y0, radiusM: 40 };

    expect(tablesFor(tile, BASE_PROFILES.wheelchair, [street]).edgeBlocked[0]).toBe(AVOIDED);
    expect(tablesFor(tile, BASE_PROFILES.wheelchair, [street, report]).edgeBlocked[0]).toBe(REPORTED);
    expect(tablesFor(tile, BASE_PROFILES.wheelchair, [street, report, flood]).edgeBlocked[0]).toBe(CLOSED);
  });

  test('sums nearby penalty areas and ignores penalties outside their radius', () => {
    const tile = makeTile();
    const near1: AvoidOverride = { type: 'penalty', cause: 'report', hazard: 'broken_surface', x: X0 + 250, y: Y0, radiusM: 20, extraM: 250 };
    const near2: AvoidOverride = { type: 'penalty', cause: 'report', hazard: 'light_out', x: X0 + 260, y: Y0, radiusM: 30, extraM: 100 };
    const far: AvoidOverride = { type: 'penalty', cause: 'report', hazard: 'no_curb_ramp', x: X0 + 5000, y: Y0, radiusM: 20, extraM: 250 };

    const tb = tablesFor(tile, BASE_PROFILES.standard, [near1, near2, far]);
    expect(tb.edgeAdd[0]).toBe(350);
  });

  test('blocks only the matching internal node for point avoids', () => {
    const tile = makeTile();
    const tb = tablesFor(tile, BASE_PROFILES.standard, [{ type: 'point', x: X0 + 500, y: Y0 }]);
    expect(tb.nodeBlocked[0]).toBe(0);
    expect(tb.nodeBlocked[1]).toBe(AVOIDED);
  });
});
