// Locks and opens what a walker shares. The key is made on the walker's phone and travels only after the "#" of the
// link, which browsers never send, so the server stores text it cannot read.
//
// Every box is bound to its share and its purpose: "route", "name" or "pos:<number>". A box cannot be moved to another
// share, and an old position cannot be shown as a newer one.

const KEY = /^[A-Za-z0-9_-]{43}$/;
export const SHARE_ID = /^[A-Za-z0-9_-]{22}$/;

function toText(bytes) {
  return btoa(String.fromCharCode(...bytes)).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

function toBytes(text) {
  const letters = atob(text.replace(/-/g, '+').replace(/_/g, '/'));
  return Uint8Array.from(letters, (letter) => letter.charCodeAt(0));
}

export const randomText = (length) => toText(crypto.getRandomValues(new Uint8Array(length)));
export const newKey = () => randomText(32);

export function readKey(text) {
  return crypto.subtle.importKey('raw', toBytes(text), 'AES-GCM', false, ['encrypt', 'decrypt']);
}

const purpose = (shareId, label) => new TextEncoder().encode(`landas-hatid:v1:${shareId}:${label}`);

export async function seal(key, shareId, label, value) {
  const iv = crypto.getRandomValues(new Uint8Array(12));
  const plain = new TextEncoder().encode(JSON.stringify(value));
  const sealed = await crypto.subtle.encrypt({ name: 'AES-GCM', iv, additionalData: purpose(shareId, label) }, key, plain);
  // A long route is too much for one call of String.fromCharCode, so it is written in pieces of whole letters.
  const bytes = new Uint8Array(sealed);
  let ct = '';
  for (let i = 0; i < bytes.length; i += 3000) ct += toText(bytes.subarray(i, i + 3000));
  return { iv: toText(iv), ct };
}

// Throws when the key, the share or the label does not match.
export async function open(key, shareId, label, box) {
  const parts = { name: 'AES-GCM', iv: toBytes(box.iv), additionalData: purpose(shareId, label) };
  const plain = await crypto.subtle.decrypt(parts, key, toBytes(box.ct));
  return JSON.parse(new TextDecoder().decode(plain));
}

// The route and the name are stored as "iv.ct".
export function openPacked(key, shareId, label, packed) {
  const [iv, ct] = packed.split('.');
  return open(key, shareId, label, { iv, ct });
}

export const linkFor = (shareId, key) => `${location.origin}/h/${shareId}#k=${key}`;

export function keyFromLink(hash) {
  const key = new URLSearchParams(hash.slice(1)).get('k');
  return key && KEY.test(key) ? key : null;
}
