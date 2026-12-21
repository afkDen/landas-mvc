import { paraglideVitePlugin } from '@inlang/paraglide-js';
import react from '@vitejs/plugin-react';
import { build, defineConfig, type Plugin } from 'vite';
import { splitMessages } from './src/i18n/split-messages';

/**
 * Writes opening.js, a small plain script for the page's head. It is built on its own because the head needs it at once,
 * while the screens are modules that wait for the page.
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
      const built = await build({
        configFile: false,
        logLevel: 'error',
        define: { __MAP_HOME_FILES__: JSON.stringify([...files].sort().map((f) => `/app/${f}`)) },
        publicDir: false,
        build: { write: false, target: 'es2023', lib: { entry: 'src/app/opening.ts', formats: ['iife'], name: 'opening' } },
      });
      const { output } = (Array.isArray(built) ? built[0] : built) as { output: { code?: string }[] };
      this.emitFile({ type: 'asset', fileName: 'opening.js', source: `${output[0]!.code!.trim()}\n` });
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
