import { describe, expect, test } from 'vitest';
import { canReload, filesIn, filesInCss, filesInScript, hasFixedContent, isPublicFile, mayTakeOver, neutralPage, neverChanges, pageFor } from './rules';

describe('what is kept', () => {
  test.each([
    ['/', '/'], ['/place/n123', '/'], ['/station/lrt1-carriedo', '/'], ['/plan', '/plan'], ['/plan/', '/plan'], ['/go', '/go'], ['/offline', '/offline'],
  ])('%s opens from the kept page %s', (address, page) => expect(pageFor(address)).toBe(page));

  test.each(['/saved', '/account/manage', '/console', '/admin', '/moderation/photos', '/h/abc', '/hatid', '/reports/mine', '/needs', '/place/a/b'])(
    '%s is never answered from a copy of its own', (address) => expect(pageFor(address)).toBeNull());

  test.each(['/app/screens.js', '/css/landas.css', '/js/site.js', '/fonts/a.woff2', '/icons/sprite.svg', '/lib/bootstrap/dist/css/bootstrap.min.css', '/favicon.svg'])(
    '%s is a public file', (path) => expect(isPublicFile(path)).toBe(true));

  test.each(['/api/reports', '/api/map/context', '/reports/photos/1', '/account/export', '/console/evidence.pdf', '/h/abc', '/app/'])(
    '%s is never stored', (path) => expect(isPublicFile(path)).toBe(false));

  test('only data under a version folder never changes', () => {
    expect(neverChanges('data/v202612210951/graph/tiles.json')).toBe(true);
    expect(neverChanges('latest.json')).toBe(false);
  });

  test('finds the files a page and a style sheet need, and leaves links alone', () => {
    const html = '<link href="/css/a.css?v=1&amp;b=2"><script src="/app/screens.js"></script><a href="/saved">x</a><img src="https://other.test/a.png"><a href="/account/manage">y</a>';
    expect(filesIn(html)).toEqual(['/css/a.css?v=1&b=2', '/app/screens.js']);
    const css = "@font-face{src:url('../fonts/a.woff2')} a{background:url(data:x)} b{mask:url(#m)} i{background:url(https://other.test/x.png)}";
    expect(filesInCss(css, 'https://landas.test/css/fonts.css')).toEqual(['/fonts/a.woff2']);
  });
});

describe('scripts and styles', () => {
  test('a module brings its own files', () => {
    const script = "import { a } from './walk.js';\nconst b = await Promise.all([import('./share.js'), import(\"../site.js\")]); import x from 'react';";
    expect(filesInScript(script, 'https://landas.test/js/hatid/bar.js?v=1')).toEqual(['/js/hatid/walk.js', '/js/hatid/share.js', '/js/site.js']);
  });
  test('a file without a version in its address is asked for again', () => {
    const at = (path: string) => hasFixedContent(new URL(path, 'https://landas.test'));
    expect([at('/css/a.css?v=1'), at('/app/screens.js'), at('/js/hatid/share.js'), at('/lib/bootstrap/dist/css/bootstrap.min.css')]).toEqual([true, true, false, false]);
  });
});

describe('the page without an account', () => {
  const page = (account: string, user: unknown) =>
    `<html lang="en" data-account="${account}"><script type="application/json" id="landas-context">${JSON.stringify({ user, antiforgeryToken: 'secret' })}</script>` +
    '<form><input name="__RequestVerificationToken" type="hidden" value="secret" /></form></html>';

  test('holds no token and says it is a copy', () => {
    const kept = neutralPage(page('', null), 'fil');
    expect(kept).not.toContain('secret');
    expect(kept).toContain('<html lang="en" data-kept-page>');
    expect(kept).toContain('{"kept":true,"language":"fil"}');
  });

  test('a page that names a person is refused', () => {
    expect(() => neutralPage(page('8a1c', null), 'en')).toThrow();
    expect(() => neutralPage(page('', { name: 'ana' }), 'en')).toThrow();
    expect(() => neutralPage('<html><body>proxy</body></html>', 'en')).toThrow();
  });
});

describe('when a new version takes over', () => {
  test.each(['/', '/place/n1', '/saved', '/help', '/you', '/about/data'])('%s loses nothing', (path) => expect(canReload(path)).toBe(true));
  test.each(['/go', '/plan', '/offline', '/reports/create', '/saved/create', '/needs/create', '/settings', '/account/login', '/hatid', '/checks/1', '/console'])(
    '%s may hold something', (path) => expect(canReload(path)).toBe(false));

  test('one walk in another tab holds the update back', () => {
    expect(mayTakeOver([])).toBe(true);
    expect(mayTakeOver(['/', '/saved'])).toBe(true);
    expect(mayTakeOver(['/', '/go'])).toBe(false);
  });
});
