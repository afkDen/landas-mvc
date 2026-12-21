/**
 * Offline use in a real browser. Run by hand against a running app; it is not part of CI, because it downloads map data
 * and makes two throwaway accounts.
 *
 *   npm install --no-save playwright && npx playwright install chromium
 *   node checks/offline.mjs [http://localhost:5000] [folder for pictures] [phone,desktop,accounts,needs,update]
 */
import assert from 'node:assert/strict';
import http from 'node:http';
import { chromium } from 'playwright';

const [base = 'http://localhost:5000', pictures = '', only = ''] = process.argv.slice(2);
const PATEROS = { latitude: 14.5445, longitude: 121.0675 };
const SIZES = { phone: { viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true }, desktop: { viewport: { width: 1440, height: 900 } } };

const browser = await chromium.launch({ args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });

async function open(size = 'phone', options = {}) {
  const context = await browser.newContext({ ...SIZES[size], geolocation: PATEROS, permissions: ['geolocation'], timezoneId: 'Asia/Manila', ...options });
  const page = await context.newPage();
  // A moved test position arrives with a short "position unavailable" first. A phone does not do that.
  await page.addInitScript(() => {
    const own = navigator.geolocation;
    const watch = own.watchPosition.bind(own);
    own.watchPosition = (ok, bad, settings) => watch(ok, (error) => error.code !== 2 && bad?.(error), settings);
    // The app reads and removes its hand-over at a reload; the check needs the way too.
    const trip = sessionStorage.getItem('landas.trip.v1');
    if (trip) sessionStorage.setItem('check.trip', trip);
    // The day look, at any hour.
    localStorage.setItem('landas.modes.v1', JSON.stringify({ night: { on: false, until: Date.now() + 9e6 }, rain: null }));
  });
  page.on('pageerror', (error) => { throw error; });
  return { context, page };
}
const picture = (page, name) => pictures && page.screenshot({ path: `${pictures}/${name}.jpg`, type: 'jpeg', quality: 70 });
const text = (page) => page.locator('main').innerText();
const step = (name) => console.log(`ok  ${name}`);
const map = async (page) => {
  await page.waitForSelector('[data-idle="true"]', { timeout: 40_000 });
  await page.waitForTimeout(1500);
};
/** The service worker is in charge and has caught up with what the page read before it. */
const kept = async (page) => {
  await page.waitForFunction(() => navigator.serviceWorker.controller, null, { timeout: 40_000 });
  await page.waitForTimeout(6000);
};
const signalOff = async (context, page) => {
  await context.setOffline(true);
  assert.equal(await page.evaluate(() => fetch('/you').then(() => 'answered', () => 'no signal')), 'no signal');
};

async function savePateros(page) {
  await page.goto(`${base}/offline`);
  await page.fill('.area-cities input', 'pateros');
  await page.locator('.area-pick .ls-row').first().click();
  await page.waitForSelector('.area-step .btn-primary');
  step(await page.locator('.area-step h3').innerText());
  await picture(page, `size-${page.viewportSize().width > 700 ? 'desktop' : 'phone'}`);
  await page.locator('.area-step .btn-primary').click();
  await page.waitForSelector('.area-ready', { timeout: 120_000 });
}

/** From the map to the start of a walk to a place in Pateros. */
async function planWalk(page, size) {
  await page.getByRole('combobox').first().click();
  await page.keyboard.type(size === 'phone' ? 'San Roque Barangay Hall' : 'San Roque', { delay: 30 });
  const found = page.locator('[role=option]').filter({ hasText: 'San Roque Barangay Hall' }).first();
  await found.waitFor({ timeout: 20_000 }).catch(async (error) => { throw new Error(`search shows: ${await text(page)}`, { cause: error }); });
  await page.waitForTimeout(700);
  await picture(page, `search-${size}`);
  await found.click();
  await page.waitForURL(/\/place\//);
  await page.getByText('Directions', { exact: true }).click();
  await page.waitForURL(/\/plan/);
  await page.getByRole('button', { name: /^Start/ }).first().waitFor({ timeout: 40_000 });
  await page.waitForTimeout(3000);
  await picture(page, `plan-${size}`);
}

/** Walks the planned way to its end. `halfway` runs once in the middle. */
async function walk(context, page, size, halfway) {
  await page.getByRole('button', { name: /^Start/ }).first().click();
  await page.waitForURL(/\/go/);
  await page.waitForTimeout(1500);
  await page.reload();
  await page.waitForTimeout(4000);
  const points = await page.evaluate(() => JSON.parse(sessionStorage.getItem('check.trip')).walk.route.geometry);
  const steps = [];
  for (let i = 1; i < points.length; i++) {
    const [[x0, y0], [x1, y1]] = [points[i - 1], points[i]];
    const count = Math.max(1, Math.ceil(Math.hypot((x1 - x0) * 107_700, (y1 - y0) * 110_600) / 5));
    for (let n = 1; n <= count; n++) steps.push([x0 + ((x1 - x0) * n) / count, y0 + ((y1 - y0) * n) / count]);
  }
  const [x, y] = points.at(-1);
  for (let i = 0; i < 8; i++) steps.push([x + (i % 2) * 5e-6, y]);
  for (const [i, [longitude, latitude]] of steps.entries()) {
    if (i === Math.floor(steps.length / 2)) {
      await halfway?.();
      await picture(page, `walk-${size}`);
    }
    await context.setGeolocation({ longitude, latitude, accuracy: 5 });
    await page.waitForTimeout(900);
  }
  await page.waitForTimeout(1500);
  await picture(page, `arrived-${size}`);
  assert.match(await text(page), /arrived|made it|here/i);
}

const checks = {
  async phone() {
    const { context, page } = await open('phone');
    await page.goto(base);
    await map(page);
    await kept(page);
    await signalOff(context, page);
    await page.reload();
    await map(page);
    await picture(page, 'last-view-phone');
    step('the last map view opens without a signal');
    await page.goto(`${base}/account/manage`);
    assert.match(await text(page), /You're offline/);
    await picture(page, 'no-signal-phone');
    step('a page that needs the server says so');
    await context.setOffline(false);
    // The page tries again by itself, and the server asks to sign in.
    await page.waitForURL('**/account/login**');
    await page.waitForLoadState();
    await savePateros(page);
    await picture(page, 'saved-phone');
    await signalOff(context, page);
    await page.goto(`${base}/#16/14.5445/121.0675`);
    await page.reload();
    await map(page);
    await picture(page, 'map-phone');
    await planWalk(page, 'phone');
    step('search and planning work in the saved area');
    await walk(context, page, 'phone');
    step('a walk without a signal reaches its end');
    await context.setOffline(false);
    await page.goto(`${base}/offline`);
    await page.getByRole('button', { name: /^Remove/ }).click();
    await page.getByRole('dialog').getByRole('button', { name: 'Remove' }).click();
    await page.getByText('No downloaded areas yet').waitFor();
    assert.equal(await page.evaluate(async () => (await (await caches.open('landas-areas')).keys()).length), 0);
    step('removing the area leaves nothing of it');
    await context.close();
  },

  async desktop() {
    const { context, page } = await open('desktop');
    await page.goto(base);
    await kept(page);
    await savePateros(page);
    await picture(page, 'saved-desktop');
    await page.goto(`${base}/#16/14.5445/121.0675`);
    await page.reload();
    await map(page);
    await planWalk(page, 'desktop');
    await walk(context, page, 'desktop', () => signalOff(context, page));
    step('a walk goes on when the signal is lost halfway');
    await context.close();
  },

  async accounts() {
    const { context, page } = await open('phone');
    const everything = () => page.evaluate(async () => {
      let all = JSON.stringify({ ...localStorage }) + JSON.stringify({ ...sessionStorage });
      for (const name of await caches.keys()) {
        const cache = await caches.open(name);
        for (const request of await cache.keys()) {
          const answer = await cache.match(request);
          all += request.url;
          if (/html|json|text/.test(answer.headers.get('content-type') ?? '')) all += await answer.text();
        }
      }
      return all;
    });
    const join = async (name, place) => {
      await page.goto(`${base}/account/register`);
      const word = `${crypto.randomUUID()}Aa1`;
      await page.fill('[name=UserName]', name);
      await page.fill('[name=Password]', word);
      await page.fill('[name=PasswordAgain]', word);
      await page.locator('main form button[type=submit]').last().click();
      await page.waitForURL((url) => !url.pathname.endsWith('/register'));
      await page.goto(`${base}/needs`);
      await page.locator('.needs-tile').nth(1).click();
      await page.waitForLoadState();
      await page.goto(`${base}/saved/create`);
      await page.fill('[name=Name]', place);
      await page.fill('[name=Latitude]', '14.5450', { force: true }).catch(() => page.evaluate(() => {
        document.querySelector('[name=Latitude]').value = '14.5450';
        document.querySelector('[name=Longitude]').value = '121.0680';
      }));
      await page.evaluate(() => { document.querySelector('[name=Longitude]').value = '121.0680'; });
      await page.selectOption('[name=UseAs]', 'home');
      await page.locator('main form button[type=submit]').last().click();
      await page.waitForURL(/\/saved$/);
    };
    const leave = async () => {
      await page.goto(`${base}/account/manage`);
      await page.locator('form[action$="/account/logout"] button').first().click();
      await page.waitForLoadState();
    };
    const tag = Date.now().toString(36);
    const [ana, ben] = [`ana_${tag}`, `ben_${tag}`];

    await page.goto(base);
    await kept(page);
    await join(ana, 'Bahay ni Ana');
    await page.goto(base);
    await map(page);
    await context.setOffline(true);
    await page.reload();
    await map(page);
    assert.match(await text(page), /^Home$/m);
    assert.match(await text(page), /Wheelchair/);
    assert.ok((await everything()).includes('Bahay ni Ana'));
    await picture(page, 'signed-in-phone');
    const html = await page.evaluate(async () => (await (await caches.open((await caches.keys()).find((n) => n.startsWith('landas-app-')))).match('/offline/pages/en/')).text());
    assert.ok(!html.includes(ana) && !html.includes('Bahay ni Ana'), 'the kept page names nobody');
    step('without a signal the map still knows her needs and places');

    await context.setOffline(false);
    await leave();
    const left = await everything();
    assert.ok(!left.includes(ana) && !left.includes('Bahay ni Ana'), 'nothing of the account is left');
    await context.setOffline(true);
    await page.goto(base);
    await page.waitForTimeout(3000);
    assert.doesNotMatch(await text(page), /^Home$|Wheelchair/m);
    step('signing out clears every private copy');

    await context.setOffline(false);
    await join(ben, 'Bahay ni Ben');
    await page.goto(base);
    await map(page);
    await context.setOffline(true);
    await page.reload();
    await map(page);
    assert.match(await text(page), /^Home$/m);
    const his = await everything();
    assert.ok(his.includes('Bahay ni Ben') && !his.includes('Bahay ni Ana') && !his.includes(ana));
    step('a second account sees only its own');

    // Ben's session ends without signing out: his cookies are gone, his copies are still here.
    await context.setOffline(false);
    await context.clearCookies();
    await page.goto(base);
    await map(page);
    const after = await everything();
    assert.ok(!after.includes(ben) && !after.includes('Bahay ni Ben'));
    step('an ended session clears them too');
    await context.close();
  },

  async needs() {
    const { context, page } = await open('phone');
    await page.goto(base);
    await map(page);
    await page.getByRole('link', { name: /^Change/ }).click();
    await page.waitForURL(/\/needs\?back=/);
    await page.waitForSelector('.needs-tile[aria-pressed=true]');
    await page.waitForTimeout(500);
    await picture(page, 'needs-phone');
    await page.getByRole('button', { name: /Wheelchair/ }).click();
    await page.waitForURL((url) => url.pathname === '/');
    await map(page);
    assert.match(await text(page), /Wheelchair/);
    await page.goto(`${base}/needs`);
    assert.equal(await page.locator('.needs-tile[aria-pressed=true]').getAttribute('data-needs'), 'wheelchair');
    await page.getByRole('button', { name: /Cane|senior/i }).click();
    assert.equal(await page.locator('[data-needs-limits]:not([hidden])').getAttribute('data-needs-limits'), 'cane_senior');
    step('a visitor picks needs, and the map uses them at once');
    await context.close();

    const plain = await open('phone', { javaScriptEnabled: false });
    await plain.page.goto(`${base}/needs`);
    assert.match(await text(plain.page), /You can also sign in/);
    step('without JavaScript the page offers to sign in');
    await plain.context.close();
  },

  /** A second version of the service worker comes from a small proxy that changes only its name. */
  async update() {
    let version = 'landas-app-';
    const proxy = http.createServer((request, answer) => {
      // Always a whole answer: the browser's conditions belong to the other version.
      const asked = { ...request.headers };
      delete asked['if-none-match'];
      delete asked['if-modified-since'];
      http.get(base + request.url, { headers: { ...asked, host: new URL(base).host, 'accept-encoding': 'identity' } }, (from) => {
        const chunks = [];
        from.on('data', (chunk) => chunks.push(chunk));
        from.on('end', () => {
          let body = Buffer.concat(chunks);
          if (request.url === '/app/sw.js') body = Buffer.from(body.toString().replaceAll(/landas-app-([0-9a-f]{12})/g, `${version}$1`));
          const headers = { ...from.headers };
          delete headers['content-length'];
          delete headers['transfer-encoding'];
          delete headers.etag;
          delete headers['last-modified'];
          answer.writeHead(from.statusCode, headers).end(body);
        });
      });
    });
    await new Promise((done) => proxy.listen(0, 'localhost', done));
    const site = `http://localhost:${proxy.address().port}`;
    const { context, page } = await open('desktop');
    await page.goto(site);
    await map(page);
    await kept(page);
    const other = await context.newPage();
    await other.goto(`${site}/settings`);
    version = 'landas-app-next-';
    await page.evaluate(async () => {
      const registration = await navigator.serviceWorker.getRegistration();
      await registration.update();
      while (!registration.waiting) await new Promise((done) => setTimeout(done, 200));
    });
    const versions = () => page.evaluate(async () => (await caches.keys()).filter((name) => name.startsWith('landas-app-')));
    await page.reload();
    await map(page);
    assert.equal((await versions()).length, 2);
    step('a new version waits while a form is open in another tab');
    await other.goto(`${site}/saved`);
    await other.evaluate(() => { window.before = true; });
    await page.reload();
    await page.waitForFunction(async () => (await caches.keys()).filter((name) => name.startsWith('landas-app-')).join().match(/^landas-app-next-\w+$/), null, { timeout: 20_000 });
    await map(page);
    await other.waitForFunction(() => window.before === undefined, null, { timeout: 10_000 });
    step('it takes over when the app opens, and the other tab follows');
    await context.close();
    proxy.close();
  },
};

let failed = 0;
for (const name of only ? only.split(',') : Object.keys(checks)) {
  try {
    await checks[name]();
  } catch (error) {
    failed++;
    console.error(`FAILED ${name}: ${error.stack}`);
    await Promise.all(browser.contexts().map((context) => context.close()));
  }
}
await browser.close();
process.exit(failed ? 1 : 0);
