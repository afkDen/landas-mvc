/**
 * Runs in the page's head, before anything is drawn. On a first visit to the map it shows the map's first view as a
 * picture, exactly where the live map will draw it. It leaves the picture out when this device remembers another place,
 * when the address names one, or when data is being saved. It also asks early for the map screen's files.
 */
import { START, lastView } from '../map/start';
import { DEFAULT_PLACE, isNight, sunPosition } from '../modes/sun';
import { isLowData } from './low-data';
import { isMapRoute } from './nav';
import { fromAddress, resolveTheme, stillName, stored } from './theme';

/** Filled in by the build (vite.config.ts): the map home's own files. */
declare const __MAP_HOME_FILES__: string[];

function nightNow(now: Date): boolean {
  const asked = new URLSearchParams(location.search).get('night');
  if (asked === 'on' || asked === 'off') return asked === 'on';
  try {
    const choice = (JSON.parse(localStorage.getItem('landas.modes.v1') ?? 'null') as { night?: { on: boolean; until: number } | null } | null)?.night;
    if (choice && choice.until > now.getTime()) return choice.on;
  } catch {
    /* storage blocked: the sun decides */
  }
  return isNight(now, DEFAULT_PLACE.lat, DEFAULT_PLACE.lon);
}

function ask(href: string, how: Partial<HTMLLinkElement>) {
  document.head.append(Object.assign(document.createElement('link'), how, { href }));
}

const now = new Date();
const root = document.documentElement;
const display = fromAddress(stored());
const theme = resolveTheme(display, matchMedia('(prefers-color-scheme: dark)').matches, nightNow(now));
root.dataset.theme = theme;

if (location.pathname === '/' && !location.hash && !lastView() && !isLowData()) {
  const dusk = sunPosition(START.lon, START.lat, now).phase === 'dusk';
  const wide = matchMedia('(min-width: 481px)').matches ? '-wide' : '';
  const file = `${stillName(display, theme, dusk)}${wide}.avif`;
  root.style.setProperty('--first-view', `url("${file}")`);
  root.classList.add('first-view');
  ask(file, { rel: 'preload', as: 'image', fetchPriority: 'high' });
}

if (isMapRoute(location.pathname)) for (const file of __MAP_HOME_FILES__) ask(file, { rel: 'modulepreload' });
