/**
 * Mounts the map screens inside the Razor pages. A page holds one `<div data-landas-screen="…">`. The home, plan and go
 * screens share one router; a link to any other address is an ordinary page load from the server. The smaller parts
 * (pick, area, view) sit inside server-rendered forms and pages; README.md shows how to use them.
 */
import { StrictMode, useEffect, type ComponentType } from 'react';
import { createRoot } from 'react-dom/client';
import { createBrowserRouter, Outlet, useLocation, type RouteObject } from 'react-router';
import { RouterProvider } from 'react-router/dom';
import './app/screens.css';
import { applyDisplay, setAutoNight } from './app/display';
import { ErrorPage, LoadingFallback } from './app/RouteStates';
import { reconnect } from './app/context';
import { isLowData } from './app/low-data';
import { isMapRoute } from './app/nav';
import { holdForMap, whenQuiet } from './app/quiet';
import { getShare } from './hatid/active';
import { applyLocale, messagesReady } from './i18n';
import { localized } from './i18n/reactive';
import { onModes } from './modes/store';
import { startOffline, switchToNewVersion } from './offline/register';
import type { PartProps } from './parts/part';

/** Planning and walking have their own Back button, so the phone's bottom bar makes room, as `HideNav` does in Razor. */
function Frame() {
  const { pathname } = useLocation();
  useEffect(() => {
    const shell = document.querySelector<HTMLElement>('.shell');
    if (shell) shell.dataset.nav = isMapRoute(pathname) ? 'shown' : 'hidden';
  }, [pathname]);
  return <Outlet />;
}

/** Any address that is not a map screen belongs to the server. */
function ToServer() {
  const { pathname, search, hash } = useLocation();
  useEffect(() => window.location.replace(pathname + search + hash), [pathname, search, hash]);
  return <LoadingFallback />;
}

const routes: RouteObject[] = [
  {
    element: <Frame />,
    errorElement: <ErrorPage />,
    HydrateFallback: LoadingFallback,
    children: [
      {
        lazy: localized(() => import('./map/HomePage'), true),
        children: [
          { index: true, lazy: localized(() => import('./map/HomePanel'), true) },
          { path: 'place/:id', lazy: localized(() => import('./places/PlacePage')) },
          { path: 'station/:id', lazy: localized(() => import('./places/StationPage')) },
        ],
      },
      { path: 'plan', lazy: localized(() => import('./routing/PlanPage')) },
      { path: 'go', lazy: localized(() => import('./guidance/NavigatePage')) },
      { path: '*', Component: ToServer },
    ],
  },
];

const parts: Record<string, () => Promise<{ default: ComponentType<PartProps> }>> = {
  pick: () => import('./parts/PickSpot'),
  area: () => import('./parts/DrawArea'),
  view: () => import('./parts/ViewMap'),
  areas: () => import('./offline/SavedAreas'),
};

onModes((s) => setAutoNight(s.night.on));
applyLocale();
applyDisplay();
document.documentElement.toggleAttribute('data-low-data', isLowData());

for (const host of document.querySelectorAll<HTMLElement>('[data-landas-screen]')) {
  const name = host.dataset.landasScreen ?? '';
  if (name === 'home' || name === 'plan' || name === 'go') {
    if (isMapRoute(location.pathname)) holdForMap();
    // A new version that is waiting takes over now, before anything is drawn.
    void Promise.all([switchToNewVersion(), messagesReady('first')?.catch(() => undefined)]).then(([reloading]) =>
      !reloading && createRoot(host).render(
        <StrictMode>
          <RouterProvider router={createBrowserRouter(routes)} />
        </StrictMode>,
      ),
    );
    whenQuiet(() => void messagesReady()?.catch(() => undefined), true);
  } else if (parts[name]) {
    const props = JSON.parse(host.dataset.props || '{}') as Record<string, unknown>;
    void Promise.all([parts[name](), messagesReady()]).then(([mod]) => createRoot(host).render(<mod.default props={props} host={host} />));
  }
}

whenQuiet(() => startOffline());
window.addEventListener('online', () => void reconnect());
void reconnect();

// A live share keeps going while the walker looks at the map or walks.
if (getShare()) void import('./hatid/share').then((mod) => mod.startPublisher()).catch(() => undefined);

// Back from a page of the server: the browser may show the map as it was left, with needs or places that have changed.
window.addEventListener('pageshow', (event) => {
  if (event.persisted) window.location.reload();
});
