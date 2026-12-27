'use strict';

const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { chromium, firefox } = require('playwright');
const AxeBuilder = require('@axe-core/playwright').default;

const BASE_URL = (process.env.BASE_URL || 'http://127.0.0.1:8080').replace(/\/$/, '');
const REPORT_PATH = process.env.QA_REPORT_PATH || path.join(os.tmpdir(), 'shiva-qa-report.json');
const FORM_MIN_AGE_MS = 3500;
const WCAG_TAGS = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'];

const VIEWPORTS = [
  { name: 'desktop', width: 1280, height: 800 },
  { name: 'mobile', width: 390, height: 844 },
];

const CORE_ROUTES = [
  '/en', '/en/computer-support', '/en/computer-support/repair-services',
  '/en/computer-support/assist', '/en/computer-support/recovery', '/en/remote-support',
  '/en/about', '/en/contact', '/en/privacy',
  '/nl', '/nl/computer-support', '/nl/computer-support/repair-services',
  '/nl/computer-support/assist', '/nl/computer-support/recovery', '/nl/remote-support',
  '/nl/about', '/nl/contact', '/nl/privacy',
];

const LEGACY_REDIRECT_ROUTES = [
  { from: '/en/services', to: '/en/computer-support' },
  { from: '/nl/services', to: '/nl/computer-support' },
];

const AUDIT_ROUTES = ['/en', '/nl', '/en/computer-support', '/en/contact', '/nl/contact'];

function createResultStore() {
  return { baseUrl: BASE_URL, startedAt: new Date().toISOString(), checks: [], defects: [] };
}

function recordCheck(store, name, passed, details) {
  store.checks.push({ name, status: passed ? 'PASS' : 'FAIL', details });
  if (!passed) {
    store.defects.push({ check: name, details });
  }
}

async function fetchNoRedirect(routePath, options = {}) {
  const response = await fetch(`${BASE_URL}${routePath}`, { redirect: 'manual', ...options });
  return { status: response.status, headers: response.headers, body: await response.text() };
}

async function checkRootAndRelease(store) {
  const root = await fetchNoRedirect('/');
  const location = root.headers.get('location') || '';
  const rootOk = [301, 302].includes(root.status) && location.endsWith('/en');
  recordCheck(store, 'http.root-redirects-to-en', rootOk, { status: root.status, location });

  const release = await fetchNoRedirect('/release.txt');
  const releaseOk = release.status === 200 && release.body.trim().length > 0;
  recordCheck(store, 'http.release-marker', releaseOk, { status: release.status });
}

async function checkCoreHttpStatuses(store) {
  const failures = [];
  for (const route of CORE_ROUTES) {
    const res = await fetchNoRedirect(route);
    if (res.status !== 200) {
      failures.push({ route, status: res.status });
    }
  }
  recordCheck(store, 'http.core-routes-200', failures.length === 0, { total: CORE_ROUTES.length, failures });
}

async function checkLegacyRedirects(store) {
  const failures = [];
  for (const { from, to } of LEGACY_REDIRECT_ROUTES) {
    const res = await fetchNoRedirect(from);
    const location = res.headers.get('location') || '';
    if (res.status !== 301 || !location.endsWith(to)) {
      failures.push({ from, status: res.status, location, expected: to });
    }
  }
  recordCheck(store, 'http.legacy-services-redirects-301', failures.length === 0, { total: LEGACY_REDIRECT_ROUTES.length, failures });
}

function validateSecurityHeaders(headers) {
  const issues = [];
  const csp = headers.get('content-security-policy') || '';
  if ((headers.get('x-content-type-options') || '').toLowerCase() !== 'nosniff') issues.push('missing nosniff');
  if ((headers.get('x-frame-options') || '').toUpperCase() !== 'DENY') issues.push('missing X-Frame-Options DENY');
  if (!headers.get('referrer-policy')) issues.push('missing Referrer-Policy');
  if (!csp.includes("default-src 'none'") || !csp.includes("frame-ancestors 'none'")) issues.push('weak CSP');
  if (csp.includes('unsafe-inline') || csp.includes('unsafe-eval')) issues.push('CSP allows unsafe directive');
  if (headers.get('x-powered-by')) issues.push('X-Powered-By exposed');
  return issues;
}

async function checkSecurityRegressions(store) {
  const home = await fetchNoRedirect('/en');
  const headerIssues = validateSecurityHeaders(home.headers);
  recordCheck(store, 'security.headers', headerIssues.length === 0, { issues: headerIssues });

  const notFound = await fetchNoRedirect('/en/non-existent-qa-route-404');
  const leaks = /(Fatal error|Stack trace|Uncaught\s+[\w\\]+)/i.test(notFound.body);
  recordCheck(store, 'security.404-no-trace', notFound.status === 404 && !leaks, { status: notFound.status, leaks });

  const openRedirect = await fetchNoRedirect('//evil.example/');
  const loc = openRedirect.headers.get('location') || '';
  const redirectSafe = !loc.includes('evil.example');
  recordCheck(store, 'security.no-open-redirect', redirectSafe, { status: openRedirect.status, location: loc });

  await checkTamperedContactToken(store);
}

async function checkTamperedContactToken(store) {
  const form = new URLSearchParams({
    form_token: '1700000000.' + '0'.repeat(64),
    name: 'QA Test',
    email: 'qa@example.invalid',
    message: 'Tampered token security regression test.',
  });
  const res = await fetchNoRedirect('/en/contact', {
    method: 'POST',
    headers: { 'content-type': 'application/x-www-form-urlencoded' },
    body: form.toString(),
  });
  const ok = res.status === 422 && !(res.headers.get('location') || '').includes('sent=1');
  recordCheck(store, 'security.contact-rejects-tampered-token', ok, { status: res.status });
}

function attachPageMonitors(page, bucket) {
  page.on('console', (msg) => {
    if (msg.type() === 'error') bucket.consoleErrors.push(msg.text());
  });
  page.on('pageerror', (err) => bucket.consoleErrors.push(String(err)));
  page.on('requestfailed', (req) => bucket.assetErrors.push(`${req.url()} (${req.failure()?.errorText || 'failed'})`));
  page.on('response', (res) => {
    if (res.url().startsWith(BASE_URL) && res.status() >= 400 && !res.url().includes('/contact')) {
      bucket.assetErrors.push(`${res.status()} ${res.url()}`);
    }
  });
}

async function inspectPageMetrics(page) {
  await page.evaluate(async () => {
    for (const img of document.querySelectorAll('img[loading="lazy"]')) {
      img.scrollIntoView({ behavior: 'instant' });
      if (!img.complete) await new Promise((r) => { img.onload = img.onerror = r; setTimeout(r, 1500); });
    }
    window.scrollTo(0, 0);
  });
  return page.evaluate(() => {
    const overflow = document.documentElement.scrollWidth - window.innerWidth;
    const brokenImages = Array.from(document.querySelectorAll('img'))
      .filter((img) => !img.complete || img.naturalWidth === 0)
      .map((img) => img.getAttribute('src') || 'img');
    return { overflow, brokenImages, lang: document.documentElement.getAttribute('lang') || '' };
  });
}

async function runAxeAudit(page) {
  const results = await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze();
  return results.violations.map((v) => ({
    id: v.id,
    impact: v.impact,
    help: v.help,
    nodes: v.nodes.slice(0, 3).map((n) => n.target.join(' ')),
  }));
}

async function auditSinglePage(page, route, viewport, browserName, store) {
  const bucket = { consoleErrors: [], assetErrors: [] };
  attachPageMonitors(page, bucket);
  const response = await page.goto(`${BASE_URL}${route}`, { waitUntil: 'networkidle' });
  const metrics = await inspectPageMetrics(page);
  const violations = await runAxeAudit(page);
  const expectedLang = route.startsWith('/nl') ? 'nl' : 'en';
  const label = `${browserName}.${viewport.name}.${route}`;

  recordCheck(store, `${label}.status-and-lang`, response?.status() === 200 && metrics.lang === expectedLang, {
    status: response?.status(), lang: metrics.lang, expectedLang,
  });
  recordCheck(store, `${label}.no-overflow`, metrics.overflow <= 1, { overflowPx: metrics.overflow });
  recordCheck(store, `${label}.no-console-or-asset-errors`, bucket.consoleErrors.length === 0 && bucket.assetErrors.length === 0 && metrics.brokenImages.length === 0, {
    consoleErrors: bucket.consoleErrors, assetErrors: bucket.assetErrors, brokenImages: metrics.brokenImages,
  });
  recordCheck(store, `${label}.wcag-2.2-aa`, violations.length === 0, { violationCount: violations.length, violations });
}

async function switchAndReadLang(page, targetPath) {
  const link = page.locator(`a[href="${targetPath}"], a[href$="${targetPath}"]`).first();
  if ((await link.count()) === 0) return null;
  await link.click();
  await page.waitForLoadState('networkidle');
  return page.locator('html').getAttribute('lang');
}

async function checkLanguageSwitch(page, browserName, store) {
  await page.goto(`${BASE_URL}/en`, { waitUntil: 'networkidle' });
  const nlLang = await switchAndReadLang(page, '/nl');
  const enLang = nlLang === 'nl' ? await switchAndReadLang(page, '/en') : null;
  recordCheck(store, `${browserName}.nav.en-nl-switch`, nlLang === 'nl' && enLang === 'en', { nlLang, enLang });
}

async function submitInvalidContactForm(page, lang) {
  await page.goto(`${BASE_URL}/${lang}/contact`, { waitUntil: 'networkidle' });
  await page.waitForTimeout(FORM_MIN_AGE_MS);
  await page.fill('#contact-name', 'A');
  await page.fill('#contact-email', 'not-an-email');
  await page.fill('#contact-message', 'Short');
  const [response] = await Promise.all([
    page.waitForResponse((res) => res.url().includes(`/${lang}/contact`) && res.request().method() === 'POST'),
    page.click('form.contact-form button[type="submit"]'),
  ]);
  await page.waitForLoadState('networkidle');
  return response.status();
}

async function checkContactValidation(page, browserName, lang, store) {
  const status = await submitInvalidContactForm(page, lang);
  const errorCount = await page.locator('.form-error').count();
  const alertVisible = await page.locator('.form-alert--error').isVisible();
  const notSent = !page.url().includes('sent=1') && !page.url().includes('stored=1');
  const passed = status === 422 && alertVisible && errorCount >= 3 && notSent;
  recordCheck(store, `${browserName}.contact-validation.${lang}`, passed, {
    status, alertVisible, errorCount, finalUrl: page.url(),
  });
}

async function collectAndVerifyInternalLinks(page, store) {
  const discovered = new Set();
  for (const seed of ['/en', '/nl', '/en/contact']) {
    await page.goto(`${BASE_URL}${seed}`, { waitUntil: 'networkidle' });
    const hrefs = await page.locator('a[href]').evaluateAll((els) => els.map((e) => e.getAttribute('href') || ''));
    for (const href of hrefs) {
      if (href.startsWith('/') && !href.startsWith('//')) discovered.add(href.split('#')[0]);
    }
  }
  const broken = [];
  for (const link of discovered) {
    const res = await fetch(`${BASE_URL}${link}`, { redirect: 'follow' });
    if (res.status !== 200) broken.push({ link, status: res.status });
  }
  recordCheck(store, 'links.internal-all-200', broken.length === 0 && discovered.size > 0, {
    checked: discovered.size, broken,
  });
}

async function auditViewportRoutes(browser, browserName, store) {
  for (const viewport of VIEWPORTS) {
    for (const route of AUDIT_ROUTES) {
      const context = await browser.newContext({ viewport });
      const page = await context.newPage();
      await auditSinglePage(page, route, viewport, browserName, store);
      await context.close();
    }
  }
}

async function runBrowserSuite(browserName, browserType, store) {
  const browser = await browserType.launch();
  try {
    await auditViewportRoutes(browser, browserName, store);
    const context = await browser.newContext({ viewport: VIEWPORTS[0] });
    const page = await context.newPage();
    await checkLanguageSwitch(page, browserName, store);
    await checkContactValidation(page, browserName, 'en', store);
    await checkContactValidation(page, browserName, 'nl', store);
    if (browserName === 'chromium') await collectAndVerifyInternalLinks(page, store);
    await context.close();
  } finally {
    await browser.close();
  }
}

function summarizeAndWriteReport(store) {
  store.finishedAt = new Date().toISOString();
  const passed = store.checks.filter((c) => c.status === 'PASS').length;
  const failed = store.checks.length - passed;
  store.summary = { total: store.checks.length, passed, failed, status: failed === 0 ? 'PASS' : 'FAIL' };
  fs.writeFileSync(REPORT_PATH, JSON.stringify(store, null, 2), 'utf8');
  console.log(`QA Result: ${store.summary.status} (${passed}/${store.summary.total} checks passed)`);
  console.log(`Report written to: ${REPORT_PATH}`);
  for (const defect of store.defects) {
    console.error(`FAIL: ${defect.check} -> ${JSON.stringify(defect.details)}`);
  }
  process.exitCode = failed === 0 ? 0 : 1;
}

async function main() {
  const store = createResultStore();
  await checkRootAndRelease(store);
  await checkCoreHttpStatuses(store);
  await checkLegacyRedirects(store);
  await checkSecurityRegressions(store);
  await runBrowserSuite('chromium', chromium, store);
  await runBrowserSuite('firefox', firefox, store);
  summarizeAndWriteReport(store);
}

main().catch((err) => {
  console.error('Fatal QA runner error:', err);
  process.exit(1);
});
