// The walker's side of a share: start it, keep sending small locked updates, answer "Are you OK?", stop it.
// Only the current share is kept on this phone, without any position. It is removed when the share ends.
import { newKey, randomText, readKey, seal } from './sealing.js';
import { metersBetween, Stillness, thin } from './walk.js';

const STORED = 'landas-hatid-share-v1';
const EVERY_MS = 30_000;
const EVERY_HIDDEN_MS = 120_000;
const LOOK_MS = 10_000;
const MOVED_M = 15;
const PAUSED_AFTER_MS = 45_000;

const idle = { ask: null, tellAt: null, told: false, viewers: 0, paused: false, signedOut: false, located: 'finding', ended: null };
let status = { ...idle };
const listeners = new Set();
// Only one tab sends. It tells the others what the server answered.
const tabs = new BroadcastChannel('landas-hatid');

export function getShare() {
  try {
    const share = JSON.parse(localStorage.getItem(STORED));
    return share?.v === 1 && share.expiresAt > Date.now() ? share : null;
  } catch {
    return null;
  }
}

export function onChange(listener) {
  listeners.add(listener);
  listener(getShare(), status);
}

const tell = () => listeners.forEach((listener) => listener(getShare(), status));

function setStatus(change) {
  status = { ...status, ...change };
  tabs.postMessage(status);
  tell();
}

function keep(share) {
  if (share) localStorage.setItem(STORED, JSON.stringify(share));
  else localStorage.removeItem(STORED);
}

tabs.addEventListener('message', (event) => {
  status = event.data;
  tell();
});
addEventListener('storage', (event) => {
  if (event.key === STORED || event.key === null) tell();
});

// ---------- the server ----------

class Refused extends Error {
  constructor(code, answer) {
    super(answer?.detail ?? `HTTP ${code}`);
    this.code = code;
    this.answer = answer;
  }
}

async function send(method, path, body) {
  const token = document.querySelector('input[name="__RequestVerificationToken"]').value;
  const response = await fetch(`/api/hatid${path}`, {
    method,
    headers: { 'Content-Type': 'application/json', RequestVerificationToken: token },
    body: JSON.stringify(body),
  });
  const answer = await response.json().catch(() => null);
  if (!response.ok) throw new Refused(response.status, answer);
  return answer;
}

function hear(view) {
  const share = getShare();
  if (!share) return;
  keep({ ...share, deadlineAt: view.deadline_at, expiresAt: view.expires_at, seq: Math.max(share.seq, view.seq) });
  if (view.ask && !status.ask) navigator.vibrate?.([200, 100, 200]);
  setStatus({ ask: view.ask, tellAt: view.tell_at, told: view.told, viewers: view.viewers, paused: false, signedOut: false });
}

// ---------- start, answer, stop ----------

// walk: { name, to, line, arriveBy, distanceM }
export async function startShare(walk) {
  const id = randomText(16);
  const keyText = newKey();
  const key = await readKey(keyText);
  const route = { ...walk, line: thin(walk.line), distanceM: Math.round(walk.distanceM) };
  const started = await send('POST', '', {
    id,
    arrive_by: walk.arriveBy,
    route: await seal(key, id, 'route', route),
    // On its own as well, so the link can still say who arrived after the route is deleted.
    name: await seal(key, id, 'name', { name: walk.name }),
  });
  keep({
    v: 1, id, key: keyText, token: started.token, seq: 0, name: walk.name, to: walk.to,
    deadlineAt: walk.arriveBy, expiresAt: started.expires_at,
  });
  setStatus({ ...idle });
  startSending();
}

// answer: "ok", "more" (15 minutes) or "tell" (my contacts, now).
export async function answerCheckIn(answer) {
  const share = getShare();
  if (share) hear(await send('POST', `/${share.id}/checkin`, { token: share.token, action: answer }));
}

function finish(reason) {
  keep(null);
  setStatus({ ...idle, ended: reason });
  wake?.();
}

// reason: "arrived" or "stopped".
export async function stopShare(reason) {
  const share = getShare();
  if (!share) return;
  // Kept first: with no signal it is sent later, so the contacts are not told that the walker is late.
  if (reason === 'arrived' && !share.arrived) keep({ ...share, arrived: true });
  try {
    await send('DELETE', `/${share.id}`, { reason });
  } catch (error) {
    if (error.code !== 404) throw error;
  }
  finish(reason);
}

// Every share of this account, also one started on a phone that is lost.
export async function stopEverywhere() {
  const { ended } = await send('DELETE', '', {});
  if (getShare()) finish('stopped');
  return ended;
}

// ---------- sending positions ----------

let sending = false;
// Set while this tab sends: looks at the share again at once.
let wake = null;

export function startSending() {
  if (sending || !getShare()) return;
  sending = true;
  // The lock is held while the share is on, so a second tab waits for its turn.
  const work = () => new Promise((done) => sendUntilTheEnd(done));
  const turn = navigator.locks ? navigator.locks.request('landas-hatid-sender', work) : work();
  turn.finally(() => { sending = false; });
}

function sendUntilTheEnd(done) {
  const still = new Stillness();
  let fix = null;
  let sent = null;
  let reachedAt = Date.now();
  let failures = 0;
  let busy = false;
  let timer = 0;

  const watch = navigator.geolocation.watchPosition(
    ({ coords, timestamp }) => {
      fix = { lon: coords.longitude, lat: coords.latitude, acc: Math.round(coords.accuracy), t: timestamp };
      still.add(fix);
      if (status.located !== 'ok') setStatus({ located: 'ok' });
      if (!sent || (metersBetween(sent, fix) >= MOVED_M && Date.now() - reachedAt >= 5000)) look();
    },
    (error) => { if (error.code === error.PERMISSION_DENIED) setStatus({ located: 'denied' }); },
    { enableHighAccuracy: true, maximumAge: 5000, timeout: 30_000 },
  );
  document.addEventListener('visibilitychange', look);
  addEventListener('online', look);
  wake = look;
  look();

  function close() {
    wake = null;
    clearTimeout(timer);
    navigator.geolocation.clearWatch(watch);
    document.removeEventListener('visibilitychange', look);
    removeEventListener('online', look);
    tell();
    done();
  }

  // Sends a position after 15 meters or half a minute. Without a fresh position, it only says the phone is on.
  async function update(share) {
    const now = Date.now();
    const due = now - reachedAt >= (document.hidden ? EVERY_HIDDEN_MS : EVERY_MS);
    const fresh = fix && now - fix.t < 60_000 ? fix : null;
    if (fresh && (!sent || due || metersBetween(sent, fresh) >= MOVED_M)) {
      await sendPosition(share, fresh, still.seconds(now));
      sent = fresh;
    } else if (due) {
      hear(await send('POST', `/${share.id}/heartbeat`, { token: share.token, still_s: still.seconds(now) }));
    } else {
      return;
    }
    reachedAt = Date.now();
    failures = 0;
  }

  async function look() {
    if (busy) return;
    clearTimeout(timer);
    const share = getShare();
    if (!share) {
      if (localStorage.getItem(STORED)) finish('stopped');
      return close();
    }
    busy = true;
    try {
      // The walker is there, but the server has not heard it yet.
      if (share.arrived) {
        await stopShare('arrived');
        return close();
      }
      await update(share);
    } catch (error) {
      if (error.code === 404) {
        if (getShare()?.id === share.id) finish('stopped');
        return close();
      }
      failures++;
      if (error.code === 401) setStatus({ paused: true, signedOut: true });
      else if (!navigator.onLine || Date.now() - reachedAt > PAUSED_AFTER_MS) setStatus({ paused: true });
    } finally {
      busy = false;
    }
    timer = setTimeout(look, failures ? Math.min(120_000, 5000 * 2 ** failures) : LOOK_MS);
  }
}

async function sendPosition(share, fix, stillSeconds) {
  const key = await readKey(share.key);
  let number = (getShare()?.seq ?? share.seq) + 1;
  for (let attempt = 0; ; attempt++) {
    const box = await seal(key, share.id, `pos:${number}`, { seq: number, ...fix, still: (stillSeconds ?? 0) >= 120 });
    try {
      return hear(await send('PUT', `/${share.id}/pos`, { token: share.token, seq: number, ...box, still_s: stillSeconds }));
    } catch (error) {
      // The server already has a newer number, for example from another tab: continue after it.
      if (error.code !== 409 || attempt > 0) throw error;
      number = error.answer.seq + 1;
    }
  }
}
