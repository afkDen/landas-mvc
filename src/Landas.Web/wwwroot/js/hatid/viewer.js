// /h/{id}: what a contact sees. No account is needed. The key after the "#" opens what the server only keeps locked.
import { SHARE_ID, keyFromLink, open, openPacked, randomText, readKey } from './sealing.js';
import { showWalk } from './picture.js';
import { clock, distance, readTexts, show } from './texts.js';
import { howFresh, metersLeft } from './walk.js';

const LOOK_MS = 10_000;
const LOOK_HIDDEN_MS = 30_000;
const ANSWER_MS = 5 * 60_000;

const page = document.querySelector('[data-hatid-viewer]');
const text = readTexts(page);
const part = (name) => page.querySelector(`[data-${name}]`);
const [live, message] = ['live', 'message'].map((name) => page.querySelector(`[data-view="${name}"]`));
const id = page.dataset.hatidViewer;
const keyText = keyFromLink(location.hash);

let key;
let route = null;
let names = null;
let position = null;
let lastNumber = 0;
let answer = null;
let offline = false;
let failures = 0;
let timer = 0;

// Lets the server count people who opened the link without knowing who they are. New for every tab.
function viewerId() {
  const saved = sessionStorage.getItem('landas-hatid-viewer') ?? randomText(16);
  sessionStorage.setItem('landas-hatid-viewer', saved);
  return saved;
}

function say(title, body, name) {
  clearTimeout(timer);
  timer = null;
  document.removeEventListener('visibilitychange', lookNow);
  show(live, false);
  show(message, true);
  message.querySelector('[data-title]').textContent = title;
  message.querySelector('[data-text]').textContent = body;
  const cannot = message.querySelector('[data-cannot]');
  show(cannot, Boolean(name));
  if (name) cannot.textContent = text('hatid_viewer_cannot', { name });
}

const sayBroken = () => say(text('hatid_viewer_broken_title'), text('hatid_viewer_broken_body'));

async function sayEnded(ended) {
  if (!ended) return say(text('hatid_viewer_ended_title'), text('hatid_viewer_ended_body'), route?.name);
  const kept = ended.name ? await openPacked(key, id, 'name', ended.name).catch(() => null) : null;
  const name = route?.name ?? kept?.name;
  const time = clock(ended.at);
  const title = `hatid_viewer_${ended.reason}_title${name || ended.reason === 'expired' ? '' : '_anon'}`;
  say(text(title, { name, time }), text(`hatid_viewer_${ended.reason}_body`), ended.reason === 'arrived' ? null : name);
}

// The server knows when the walker said "I'm OK". Only when it cannot be reached is lateness worked out here.
function alarm(now) {
  if (answer.alert || !offline) return answer.alert;
  return now >= answer.deadline_at + answer.grace_s * 1000 + ANSWER_MS ? 'overdue' : null;
}

function update() {
  if (!route || !answer) return;
  const now = Date.now();
  const alert = alarm(now);
  const { name, to } = route;
  const headline = { overdue: text('hatid_viewer_overdue', { name }), stop: text('hatid_viewer_stop', { name }) }[alert]
    ?? text('hatid_viewer_walking', { name, placeName: to });
  const age = position ? howFresh(position.t, now) : null;
  const fresh = age ? text(`hatid_viewer_fresh_${age}`, { time: clock(position.t) }) : text('hatid_viewer_waiting', { name });
  const left = position ? metersLeft(route.line, position) : 0;

  part('headline').textContent = headline;
  part('head').toggleAttribute('data-alert', Boolean(alert));
  show(part('offline'), offline);
  part('name').textContent = name;
  part('fresh').textContent = fresh;
  part('walker').toggleAttribute('data-warn', age === null || age === 'old');
  part('place').textContent = to;
  part('arrive').textContent = alert ? '' : text('hatid_viewer_arrive', { time: clock(answer.deadline_at) });
  part('left').textContent = left > 30 ? text('hatid_viewer_left', { distance: distance(left) }) : '';
  live.querySelector('[data-cannot]').textContent = text('hatid_viewer_cannot', { name });
  part('call').classList.toggle('hatid-sos', Boolean(alert));
  // Say what changed in meaning, not every position.
  const news = age === 'old' ? `${headline} ${fresh}` : headline;
  if (part('announce').textContent !== news) part('announce').textContent = news;
  show(message, false);
  show(live, true);
}

function draw() {
  names ??= { start: text('share_hatid_start'), to: route.to, walker: route.name };
  const label = text('hatid_viewer_map_aria', { name: route.name, placeName: route.to });
  showWalk(part('picture'), { line: route.line, at: position, names, label });
}

async function read(view) {
  route ??= await openPacked(key, id, 'route', view.route);
  // Positions only move forward: an older one is ignored.
  if (view.pos && view.seq > lastNumber) {
    position = await open(key, id, `pos:${view.seq}`, view.pos);
    lastNumber = view.seq;
  }
  answer = view;
  offline = false;
  failures = 0;
}

async function look() {
  let response;
  try {
    response = await fetch(`/api/hatid/${id}`, { headers: { 'X-Hatid-Viewer': viewerId() }, cache: 'no-store' });
    if (!response.ok && response.status !== 404) throw new Error(response.statusText);
  } catch {
    offline = true;
    failures++;
    update();
    return plan();
  }
  if (response.status === 404) return sayEnded(null);
  const view = await response.json();
  if (view.ended) return sayEnded(view.ended);
  try {
    await read(view);
  } catch {
    // The key does not open this walk: the link was cut short or changed.
    return sayBroken();
  }
  update();
  draw();
  plan();
}

function plan() {
  clearTimeout(timer);
  timer = setTimeout(look, failures ? Math.min(60_000, LOOK_MS * failures) : document.hidden ? LOOK_HIDDEN_MS : LOOK_MS);
}

function lookNow() {
  if (document.hidden) return;
  clearTimeout(timer);
  look();
}

if (!keyText || !SHARE_ID.test(id)) {
  sayBroken();
} else {
  key = await readKey(keyText);
  document.addEventListener('visibilitychange', lookNow);
  await look();
  // "Updated just now" grows older by itself between two looks.
  setInterval(() => { if (timer) update(); }, 30_000);
}
