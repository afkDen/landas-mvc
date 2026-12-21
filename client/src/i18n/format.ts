/**
 * Numbers people can picture: rounded walking times, distances and the freshness ladder.
 * Every unit and phrase comes from messages/en.json (`fmt_*`), so other languages translate the units too.
 * Values are formatted here before they reach a message placeholder.
 */
import { getAppLocale } from './locale';
import { m } from './paraglide/messages.js';

/** Walking minutes rounded: exact under 10, nearest 5 above. Returns whole minutes (≥ 1). */
export function roundWalkMinutes(minutes: number): number {
  if (minutes < 10) return Math.max(1, Math.round(minutes));
  return Math.round(minutes / 5) * 5;
}

/** Walking time on screen: "Less than 1 min", "4 min", "25 min", "1 hr 20 min". */
export function formatWalkTime(minutes: number): string {
  if (!Number.isFinite(minutes) || minutes < 1) return m.fmt_walk_less_than_minute();
  const total = roundWalkMinutes(minutes);
  if (total < 60) return m.fmt_walk_minutes({ minutes: total });
  const hours = Math.floor(total / 60);
  const rest = total % 60;
  return rest === 0 ? m.fmt_walk_hours({ hours }) : m.fmt_walk_hours_minutes({ hours, minutes: rest });
}

/** Distance rounded: nearest 10 m under 100 m, nearest 50 m under 1 km, then one decimal km. */
export function roundDistance(meters: number): { unit: 'm'; value: number } | { unit: 'km'; value: string } {
  const d = Math.max(0, meters);
  if (d < 95) return { unit: 'm', value: Math.max(10, Math.round(d / 10) * 10) };
  if (d < 975) return { unit: 'm', value: Math.max(100, Math.round(d / 50) * 50) };
  return { unit: 'km', value: (Math.round(d / 100) / 10).toFixed(1) };
}

/** Distance on screen: "40 m", "350 m", "1.2 km". */
export function formatDistance(meters: number): string {
  const r = roundDistance(meters);
  return r.unit === 'm' ? m.fmt_distance_m({ meters: r.value }) : m.fmt_distance_km({ km: r.value });
}

/** Distance, spoken: "about 40 meters", "about 1.2 kilometers". */
export function speakDistance(meters: number): string {
  const r = roundDistance(meters);
  return r.unit === 'm' ? m.fmt_spoken_distance_m({ meters: r.value }) : m.fmt_spoken_distance_km({ km: r.value });
}

/** Clock time for arrival: "7:52 pm" (12-hour clock, lowercase am/pm). */
export function formatClock(date: Date, timeZone = 'Asia/Manila'): string {
  const parts = new Intl.DateTimeFormat('en-US', { hour: 'numeric', minute: '2-digit', hour12: true, timeZone }).formatToParts(date);
  return parts.map((p) => (p.type === 'dayPeriod' ? p.value.toLowerCase() : p.value)).join('').replace(/\u202f/g, ' ');
}

export function formatArrival(date: Date, timeZone?: string): string {
  return m.fmt_arrive({ time: formatClock(date, timeZone) });
}

/** A full date for More info: "12 December 2026" or "Disyembre 12, 2026". */
export function formatLongDate(date: Date, timeZone = 'Asia/Manila'): string {
  const tag = getAppLocale() === 'fil' ? 'fil-PH' : 'en-GB';
  return new Intl.DateTimeFormat(tag, { day: 'numeric', month: 'long', year: 'numeric', timeZone }).format(date);
}

/** The BCP 47 tag dates and numbers are formatted in for the active app language. */
export function formatTag(): 'fil-PH' | 'en-PH' {
  return getAppLocale() === 'fil' ? 'fil-PH' : 'en-PH';
}

/** "slopes, path width, and street lights", with the joining word of the active language. */
export function formatList(items: string[]): string {
  return new Intl.ListFormat(formatTag(), { type: 'conjunction' }).format(items);
}

/** "20 December" / "20 Disyembre" in Manila time (walker screens carry no year or clock). */
export function formatDayMonth(date: Date, timeZone = 'Asia/Manila'): string {
  return new Intl.DateTimeFormat(formatTag(), { day: 'numeric', month: 'long', timeZone }).format(date);
}

/** "December 2026" / "Disyembre 2026". */
export function formatMonthYear(date: Date, timeZone = 'Asia/Manila'): string {
  return new Intl.DateTimeFormat(formatTag(), { month: 'long', year: 'numeric', timeZone }).format(date);
}
