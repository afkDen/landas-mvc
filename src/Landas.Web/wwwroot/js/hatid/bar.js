// On every page. While a walk is shared it keeps sending, says so at the top, and asks "Are you OK?" when needed.
// Without a share it does nothing, so other pages stay light.
const stored = 'landas-hatid-share-v1';

if (localStorage.getItem(stored)) showBar();
addEventListener('storage', (event) => {
  if (event.key === stored && event.newValue) showBar();
});
// The start page tells this one when a share begins.
addEventListener('hatid:started', showBar);

async function showBar() {
  const [{ getShare, onChange, startSending, stopShare, answerCheckIn }, { readTexts, clock, show }] =
    await Promise.all([import('./share.js'), import('./texts.js')]);
  if (!getShare() || document.querySelector('[data-hatid-bar]')) return;
  const response = await fetch('/hatid/bar').catch(() => null);
  // The map also opens without a signal. The share goes on when the signal is back.
  if (!response) addEventListener('online', showBar, { once: true });
  if (!response?.ok) return;
  document.getElementById('main').insertAdjacentHTML('afterbegin', await response.text());

  const bar = document.querySelector('[data-hatid-bar]');
  const part = (name) => bar.querySelector(`[data-${name}]`);
  const text = readTexts(bar);
  let asked = null;

  bar.addEventListener('click', async (event) => {
    const button = event.target.closest('[data-answer]');
    if (!button) return;
    show(part('ask-error'), false);
    await answerCheckIn(button.dataset.answer).catch(() => show(part('ask-error'), true));
  });

  onChange((share, status) => {
    show(bar, Boolean(share));
    dispatchEvent(new CustomEvent('hatid:changed', { detail: { sharing: Boolean(share), ended: status.ended } }));
    if (!share) return;
    show(part('line'), !document.querySelector('[data-hatid]'));
    part('line').toggleAttribute('data-paused', status.paused);
    part('line-text').textContent =
      text(status.signedOut ? 'hatid_chip_signed_out' : status.paused ? 'hatid_chip_paused' : 'hatid_chip_text');

    show(part('checkin'), Boolean(status.ask));
    if (status.ask) {
      part('ask').textContent = status.ask === 'stop'
        ? text('hatid_checkin_stop_title')
        : text('hatid_checkin_overdue_title', { time: clock(share.deadlineAt) });
      part('ask-when').textContent = status.told
        ? text('hatid_checkin_told')
        : text('hatid_checkin_tell', { time: clock(status.tellAt) });
      show(bar.querySelector('[data-answer="tell"]'), !status.told);
      // Once per question, so a screen reader hears it and the keyboard can answer at once.
      if (asked !== status.ask) bar.querySelector('[data-answer="ok"]').focus();
    }
    asked = status.ask;
  });
  startSending();

  // The walking screen says when the walk is over. Contacts must hear it, so it is tried until the server answers.
  const arrive = () => stopShare('arrived').catch(() => setTimeout(arrive, 15_000));
  addEventListener('hatid:arrived', arrive);
}
