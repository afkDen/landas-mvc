// /hatid: start sharing the planned walk, send the link, stop. The page holds every step; this shows the right one.
import { linkFor } from './sealing.js';
import { getShare, onChange, startShare, stopShare } from './share.js';
import { showWalk } from './picture.js';
import { clock, readTexts, show } from './texts.js';

const NAME = 'landas-hatid-name';
const FIVE_MINUTES = 5 * 60_000;

const page = document.querySelector('[data-hatid]');
const text = readTexts(page);
const part = (name) => page.querySelector(`[data-${name}]`);
const views = [...page.querySelectorAll('[data-view]')];
const walk = readWalk();
let shown = 'intro';

// The walk chosen on the map. The map hands it over through this tab's own storage and takes it back later.
function readWalk() {
  try {
    const { walk: planned } = JSON.parse(sessionStorage.getItem('landas.trip.v1'));
    const { geometry, durationS, distanceM } = planned.route;
    return geometry.length > 1 ? { to: planned.to.name, line: geometry, durationS, distanceM } : null;
  } catch {
    return null;
  }
}

function go(view) {
  if (view === shown) return;
  shown = view;
  views.forEach((element) => show(element, element.dataset.view === view));
  const open = views.find((element) => element.dataset.view === view);
  open.querySelector('h1').focus({ preventScroll: true });
  scrollTo(0, 0);
}

function draw(view, walker) {
  const names = { start: text('share_hatid_start'), to: walk.to, walker };
  const label = text('hatid_start_to', { placeName: walk.to });
  showWalk(views.find((element) => element.dataset.view === view).querySelector('[data-picture]'), { line: walk.line, at: null, names, label });
}

// ---------- start ----------

const form = part('start');
const arrivals = [...form.elements.arrive];

// The walk's own time and a little more, up to the next five minutes; then 15 and 30 minutes later.
function offerArrivals() {
  const first = Math.ceil((Date.now() + walk.durationS * 1150 + FIVE_MINUTES) / FIVE_MINUTES) * FIVE_MINUTES;
  arrivals.forEach((choice, i) => {
    const at = first + i * 3 * FIVE_MINUTES;
    choice.value = at;
    choice.labels[0].textContent = text(i ? 'hatid_start_arrive_extra' : 'hatid_start_arrive_option', { time: clock(at) });
  });
}

function markName(missing) {
  const field = form.elements.name;
  show(part('name-error'), missing);
  field.classList.toggle('is-invalid', missing);
  field.setAttribute('aria-invalid', String(missing));
}
form.elements.name.addEventListener('input', () => markName(false));

form.addEventListener('submit', async (event) => {
  event.preventDefault();
  const field = form.elements.name;
  const name = field.value.trim();
  markName(!name);
  if (!name) return field.focus();

  localStorage.setItem(NAME, name);
  const button = form.querySelector('[type="submit"]');
  button.disabled = true;
  show(part('start-error'), false);
  try {
    await startShare({ name, to: walk.to, line: walk.line, distanceM: walk.distanceM, arriveBy: Number(form.elements.arrive.value) });
    dispatchEvent(new Event('hatid:started'));
  } catch (error) {
    part('start-error').textContent = error.answer?.detail ?? text('hatid_start_error');
    show(part('start-error'), true);
  } finally {
    button.disabled = false;
  }
});

// ---------- while sharing ----------

part('send').addEventListener('click', async () => {
  const link = document.getElementById('hatid-link').value;
  const said = part('sent');
  said.textContent = '';
  if (navigator.share) {
    try {
      return await navigator.share({ text: text('hatid_active_share_text'), url: link });
    } catch (error) {
      if (error.name === 'AbortError') return;
    }
  }
  try {
    await navigator.clipboard.writeText(link);
    said.textContent = text('hatid_active_copied');
  } catch {
    said.textContent = text('hatid_active_manual');
    document.getElementById('hatid-link').select();
  }
});

const dialog = page.querySelector('dialog');
part('stop').addEventListener('click', () => dialog.showModal());
part('keep').addEventListener('click', () => dialog.close());
part('stop-now').addEventListener('click', () => { dialog.close(); end('stopped'); });
part('arrived').addEventListener('click', () => end('arrived'));

async function end(reason) {
  show(part('stop-error'), false);
  await stopShare(reason).catch(() => show(part('stop-error'), true));
}

function sayHowItGoes(share, status) {
  document.getElementById('hatid-link').value = linkFor(share.id, share.key);
  part('body').textContent = text('hatid_active_body', { placeName: share.to });
  const trouble = status.signedOut ? 'hatid_chip_signed_out'
    : status.paused ? 'hatid_active_paused'
      : { finding: 'hatid_active_finding', denied: 'hatid_active_location_off' }[status.located];
  const where = part('where');
  show(where, Boolean(trouble));
  where.toggleAttribute('data-warn', status.paused || status.located === 'denied');
  if (trouble) where.lastElementChild.textContent = text(trouble);
  part('viewers').lastElementChild.textContent = text(`viewers_${Math.min(status.viewers, 2)}`).replace('2', status.viewers);
}

function update(share, status) {
  if (share) {
    sayHowItGoes(share, status);
    if (shown !== 'live') {
      // The walk itself is known only in the tab that planned it. Drawn after the step is visible, because a map needs its size.
      go('live');
      if (walk?.to === share.to) draw('live', share.name);
    }
  } else if (status.ended || shown === 'live') {
    part('ended').textContent = text(status.ended === 'arrived' ? 'hatid_ended_arrived_body' : 'hatid_ended_body');
    go('ended');
  }
}

if (!getShare() && walk && page.dataset.signedIn === 'yes') {
  form.elements.name.value = localStorage.getItem(NAME) ?? '';
  part('to').textContent = text('hatid_start_to', { placeName: walk.to });
  offerArrivals();
  go('start');
  draw('start', '');
}
onChange(update);
