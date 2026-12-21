/**
 * Runs in the head of every page, before anything reads this browser's storage. Built on its own as /app/device.js.
 */
import { LOW_DATA_KEY, isLowData } from '../app/low-data';
import { SEEN_CACHE, clearPrivate, settleAccount } from './private-data';

const root = document.documentElement;

function forgetSeen() {
  if ('caches' in window) void caches.delete(SEEN_CACHE).catch(() => false);
}

/** Storage can be blocked; the page then works without copies. */
function quietly(work: () => void) {
  try {
    work();
  } catch {
    /* storage blocked */
  }
}

// A page kept for use without a signal names no account, so it changes nothing.
const { account } = root.dataset;
if (account !== undefined) {
  quietly(() => {
    settleAccount(sessionStorage, account);
    if (settleAccount(localStorage, account)) forgetSeen();
  });
}

// Signing out clears at once, even when the next page never arrives.
document.addEventListener('submit', (event) => {
  if (!(event.target instanceof HTMLFormElement) || !/\/account\/logout$/.test(new URL(event.target.action).pathname)) return;
  quietly(() => {
    clearPrivate(sessionStorage);
    clearPrivate(localStorage);
  });
  forgetSeen();
});

navigator.serviceWorker?.controller?.postMessage({ type: 'LANGUAGE', language: root.lang });

document.addEventListener('DOMContentLoaded', () => {
  // The "Low-data mode" switch in Settings is kept on this device, not with the account.
  const lowData = document.querySelector<HTMLInputElement>('input[data-low-data]');
  if (lowData) {
    lowData.checked = isLowData();
    lowData.closest<HTMLElement>('[hidden]')?.removeAttribute('hidden');
    lowData.addEventListener('change', () => quietly(() => localStorage.setItem(LOW_DATA_KEY, lowData.checked ? '1' : '0')));
  }
  // The "no signal" page tries again by itself once there is a connection.
  const retry = document.querySelector('[data-retry]');
  if (retry) {
    retry.addEventListener('click', () => location.reload());
    window.addEventListener('online', () => location.reload());
  }
});
