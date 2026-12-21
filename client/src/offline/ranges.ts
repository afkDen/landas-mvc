/** Byte ranges of the national map archives that a saved area keeps on the device. */
export interface ByteRange {
  start: number;
  length: number;
}

/**
 * Sorts, de-duplicates and joins ranges. Two ranges join when the gap between them is at most `gap` bytes (reading a
 * small gap costs less than another request), as long as the joined block stays under `maxBlock` bytes.
 */
export function mergeRanges(ranges: ByteRange[], gap = 32 * 1024, maxBlock = 4 * 1024 * 1024): ByteRange[] {
  const sorted = ranges.filter((r) => r.length > 0).sort((a, b) => a.start - b.start || b.length - a.length);
  const out: ByteRange[] = [];
  for (const r of sorted) {
    const last = out.at(-1);
    const end = r.start + r.length;
    if (last) {
      const lastEnd = last.start + last.length;
      if (end <= lastEnd) continue; // inside the previous block
      const joined = end - last.start;
      if (r.start - lastEnd <= gap && (joined <= maxBlock || r.start < lastEnd)) {
        last.length = joined;
        continue;
      }
    }
    out.push({ start: r.start, length: r.length });
  }
  return out;
}

/** The block that holds all of the range, from blocks sorted by start; null when none does. */
export function findBlock<T extends ByteRange>(blocks: readonly T[], { start, length }: ByteRange): T | null {
  let lo = 0;
  let hi = blocks.length - 1;
  let best = -1;
  while (lo <= hi) {
    const mid = (lo + hi) >> 1;
    if (blocks[mid]!.start <= start) {
      best = mid;
      lo = mid + 1;
    } else hi = mid - 1;
  }
  // Blocks overlap when two areas share streets, so a block that starts earlier may be the one that reaches far enough.
  for (let i = best; i >= 0; i--) {
    const b = blocks[i]!;
    if (b.start + b.length >= start + length) return b;
  }
  return null;
}

export const totalBytes = (ranges: readonly ByteRange[]) => ranges.reduce((sum, r) => sum + r.length, 0);

/** Reads a plain `bytes=a-b` header; null for anything else. */
export function parseRange(header: string | null): ByteRange | null {
  const m = /^bytes=(\d+)-(\d+)$/.exec(header?.trim() ?? '');
  if (!m) return null;
  const start = Number(m[1]);
  const end = Number(m[2]);
  return end >= start ? { start, length: end - start + 1 } : null;
}
