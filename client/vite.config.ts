import { paraglideVitePlugin } from '@inlang/paraglide-js';
import react from '@vitejs/plugin-react';
import { createHash } from 'node:crypto';
import { readFileSync, readdirSync } from 'node:fs';
import { build, defineConfig, type Plugin, type Rolldown } from 'vite';
import { splitMessages } from './src/i18n/split-messages';

/** Builds one plain script on its own, for places where a module cannot load. */
async function plainScript(entry: string, define: Record<string, string> = {}): Promise<string> {
  const built = await build({
    configFile: false,
    logLevel: 'error',
    define,
    publicDir: false,
    build: { write: false, target: 'es2023', lib: { entry, formats: ['iife'], name: 'landas' } },
  });
  const { output } = (Array.isArray(built) ? built[0] : built) as { output: { code?: string }[] };
  return `${output[0]!.code!.trim()}\n`;
}

const mark = (content: string | Uint8Array) => createHash('sha256').update(content).digest('hex').slice(0, 12);

/** Pictures of the map's first view: only one of them is ever shown, on a first visit, so they are not kept. */
const NOT_KEPT = /^map\/start\//;

/**
 * Writes sw.js with the list of files to keep. Files with a hash in their name need no mark. Runs last, so the marks
 * are taken from the final files.
 */
function serviceWorker(): Plugin {
  return {
    name: 'landas-service-worker',
    apply: 'build',
    enforce: 'post',
    async generateBundle(_, bundle) {
      const files: [string, string][] = Object.values(bundle).map((file: Rolldown.OutputAsset | Rolldown.OutputChunk) => [
        file.fileName, /^(chunks|assets)\//.test(file.fileName) ? '' : mark(file.type === 'chunk' ? file.code : file.source),
      ]);
      for (const entry of readdirSync('public', { recursive: true, withFileTypes: true })) {
        if (!entry.isFile()) continue;
        const path = `${entry.parentPath}/${entry.name}`.replaceAll('\\', '/');
        files.push([path.replace(/^.*?public\//, ''), mark(readFileSync(path))]);
      }
      const kept = files.filter(([name]) => !NOT_KEPT.test(name)).map(([name, content]) => [`/app/${encodeURI(name)}`, content]).sort(([a], [b]) => (a! < b! ? -1 : 1));
      const source = await plainScript('src/offline/sw.ts', { __APP_FILES__: JSON.stringify(kept), __APP_VERSION__: JSON.stringify(mark(JSON.stringify(kept))) });
      this.emitFile({ type: 'asset', fileName: 'sw.js', source });
    },
  };
}

/**
 * Writes opening.js, a small plain script for the page's head. It is built on its own because the head needs it at once,
 * while the screens are modules that wait for the page. device.js is the same kind of script, for the head of every page.
 */
function openingScript(): Plugin {
  return {
    name: 'landas-opening',
    apply: 'build',
    async generateBundle(_, bundle) {
      const files = new Set<string>();
      const add = (name: string) => {
        const file = bundle[name];
        if (file?.type !== 'chunk' || files.has(name) || file.isEntry) return;
        files.add(name);
        file.imports.forEach(add);
      };
      for (const file of Object.values(bundle)) {
        if (file.type === 'chunk' && /\/map\/Home(Page|Panel)\.tsx$/.test(file.facadeModuleId?.replaceAll('\\', '/') ?? '')) add(file.fileName);
      }
      const homeFiles = JSON.stringify([...files].sort().map((f) => `/app/${f}`));
      this.emitFile({ type: 'asset', fileName: 'opening.js', source: await plainScript('src/app/opening.ts', { __MAP_HOME_FILES__: homeFiles }) });
      this.emitFile({ type: 'asset', fileName: 'device.js', source: await plainScript('src/offline/device.ts') });
    },
  };
}

/** Third-party style sheets may bring Windows line ends; the committed files always have "\n". */
function unixLines(): Plugin {
  return {
    name: 'landas-unix-lines',
    apply: 'build',
    enforce: 'post',
    generateBundle(_, bundle) {
      for (const file of Object.values(bundle)) {
        if (file.type === 'chunk') file.code = file.code.replaceAll('\r\n', '\n');
        else if (typeof file.source === 'string') file.source = file.source.replaceAll('\r\n', '\n');
      }
    },
  };
}

// The Razor pages load /app/opening.js, /app/screens.js and /app/screens.css; the rest is fetched by name from there.
export default defineConfig({
  base: '/app/',
  plugins: [
    react(),
    paraglideVitePlugin({
      project: './project.inlang',
      outdir: './src/i18n/paraglide',
      outputStructure: 'locale-modules',
      emitTsDeclarations: true,
      strategy: ['localStorage', 'globalVariable', 'baseLocale'],
    }),
    splitMessages(),
    openingScript(),
    unixLines(),
    serviceWorker(),
  ],
  build: {
    outDir: '../src/Landas.Web/wwwroot/app',
    emptyOutDir: true,
    target: 'es2023',
    sourcemap: false,
    rolldownOptions: {
      input: { screens: 'src/screens.tsx' },
      output: {
        entryFileNames: '[name].js',
        chunkFileNames: 'chunks/[name]-[hash].js',
        assetFileNames: (asset) => (asset.names?.[0] === 'screens.css' ? 'screens.css' : 'assets/[name]-[hash][extname]'),
      },
    },
  },
});
