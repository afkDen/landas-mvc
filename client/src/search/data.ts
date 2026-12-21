/**
 * The one way search reads its data files. The service worker answers from a saved area when it holds the file, so the
 * same read works without a signal.
 */
export interface DataFile {
  bytes: Uint8Array;
  from: 'device' | 'network';
}

export class DataUnavailableError extends Error {
  constructor(
    readonly path: string,
    readonly offline: boolean,
  ) {
    super(`Data file not available: ${path}`);
    this.name = 'DataUnavailableError';
  }
}

export async function readDataFile(path: string, baseUrl: string): Promise<DataFile> {
  let res: Response;
  try {
    res = await fetch(`${baseUrl}/${path}`);
  } catch {
    throw new DataUnavailableError(path, true);
  }
  if (!res.ok) throw new DataUnavailableError(path, false);
  return { bytes: new Uint8Array(await res.arrayBuffer()), from: res.headers.has('X-Saved-Area') ? 'device' : 'network' };
}

/** Gzip bodies are decoded here (GitHub Pages does not add Content-Encoding to .gz files); plain bytes pass through. */
export async function decodeJson<T>(bytes: Uint8Array): Promise<T> {
  let raw = bytes;
  if (bytes.length > 2 && bytes[0] === 0x1f && bytes[1] === 0x8b) {
    const stream = new Blob([bytes as BlobPart]).stream().pipeThrough(new DecompressionStream('gzip'));
    raw = new Uint8Array(await new Response(stream).arrayBuffer());
  }
  return JSON.parse(new TextDecoder().decode(raw)) as T;
}
