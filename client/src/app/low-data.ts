/**
 * Low-data mode: text first, fewer pictures, nothing big downloaded on its own. The map home shows a still picture until
 * the walker asks for the live map. On when the browser asks to save data (Save-Data), or when this device says so.
 * Free of screen code: the very first paint reads it too (opening.ts).
 */
export const LOW_DATA_KEY = 'landas.lowdata.v1';

export function isLowData(): boolean {
  try {
    const choice = localStorage.getItem(LOW_DATA_KEY);
    if (choice === '1') return true;
    if (choice === '0') return false;
  } catch {
    /* storage blocked */
  }
  const { connection } = navigator as Navigator & { connection?: { saveData?: boolean } };
  return connection?.saveData === true;
}
