import { m } from '../i18n';
import type { FacilityKind } from './stations-types';

/** A facility's plain name (the walker word is elevator, never lift). */
export const facilityLabel = (kind: FacilityKind) =>
  ({ elevator: m.station_facility_elevator, escalator: m.station_facility_escalator, ramp: m.station_facility_ramp, toilet: m.station_facility_toilet })[kind]();
