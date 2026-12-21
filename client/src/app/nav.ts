/** Addresses of the server's own pages that the map screens lead to. */
export const pages = {
  saved: '/saved',
  offline: '/offline',
  hatid: '/hatid',
  /** Your needs, with the way back to this screen. */
  needs: (backTo: string) => `/needs?back=${encodeURIComponent(backTo)}`,
  settings: '/settings',
  aboutData: '/about/data',
  coverage: '/about/coverage',
  report: (id: string) => `/reports/details/${encodeURIComponent(id)}`,
  signIn: (backTo: string) => `/account/login?returnUrl=${encodeURIComponent(backTo)}`,
  /** A new report at this spot. The place goes after the "#", so it never reaches the server before the report is sent. */
  newReport: (at: { lon: number; lat: number }, more: { kind?: string; what?: string } = {}) => {
    const spot = new URLSearchParams({ lat: at.lat.toFixed(6), lng: at.lon.toFixed(6), ...(more.kind && { kind: more.kind }), ...(more.what && { what: more.what }) });
    return `/reports/create#${spot}`;
  },
};

/** The screens where one map stays on the page while the task over it changes. */
export function isMapRoute(pathname: string): boolean {
  return pathname === '/' || /^\/(place|station)\//.test(pathname);
}
