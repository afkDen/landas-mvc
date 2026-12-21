import { m } from '../i18n/paraglide/messages.js';
import { writeHeaders } from './context';

/** A failed call, with the server's plain sentence (the `detail` of its problem details) or our own. */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string,
    readonly detail: string,
  ) {
    super(code);
  }
}

/** JSON call to this app's own server. Never cached; every failure becomes a plain sentence. */
export async function api<T>(method: 'GET' | 'POST' | 'PUT' | 'DELETE', path: string, body?: unknown, more: RequestInit = {}): Promise<T> {
  const write = method !== 'GET';
  let res: Response;
  try {
    res = await fetch(path, {
      credentials: 'same-origin',
      cache: 'no-store',
      ...more,
      method,
      headers: { Accept: 'application/json', ...(write && { 'Content-Type': 'application/json', ...writeHeaders() }), ...(more.headers as Record<string, string>) },
      body: write ? JSON.stringify(body ?? {}) : undefined,
    });
  } catch {
    throw new ApiError(0, 'offline', m.app_error_offline());
  }
  if (res.ok) return (res.status === 204 ? undefined : await res.json()) as T;
  let problem: { code?: string; detail?: string } = {};
  try {
    problem = (await res.json()) as typeof problem;
  } catch {
    // Not JSON, for example a proxy's error page: the general sentence below is all we can say.
  }
  throw new ApiError(res.status, problem.code ?? 'server', problem.detail ?? m.app_error_server());
}
