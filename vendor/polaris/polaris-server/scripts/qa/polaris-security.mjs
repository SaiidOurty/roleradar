// Polaris security checks against a running server with an EMPTY throwaway database (never production):
//   BASE=http://127.0.0.1:4390 ADMIN_USERNAME=... ADMIN_PASSWORD=... CRON_SECRET=... node scripts/qa/polaris-security.mjs
import { existsSync } from 'node:fs';
import http from 'node:http';
const BASE = process.env.BASE ?? 'http://127.0.0.1:4390';
if (!/\/\/(127\.0\.0\.1|localhost)[:/]/.test(BASE)) throw new Error('Local servers only');
const { ADMIN_USERNAME: username, ADMIN_PASSWORD: password, CRON_SECRET } = process.env;
let bad = 0;
const check = (name, ok, extra = '') => { if (!ok) bad++; console.log(`${ok ? 'ok  ' : 'FAIL'} ${name}${ok ? '' : ` ${extra}`}`); };
let ipN = 1;
// Raw http so paths are sent exactly as written and headers like Origin can be set.
const call = (path, { method = 'POST', body, headers = {}, ip = '198.51.100.250' } = {}) => new Promise((done, no) => {
  const u = new URL(BASE);
  const data = body === undefined ? undefined : Buffer.isBuffer(body) || typeof body === 'string' ? body : JSON.stringify(body);
  const r = http.request({ host: u.hostname, port: u.port, path, method, headers: { 'content-type': 'application/json', 'x-forwarded-for': ip, ...(data ? { 'content-length': Buffer.byteLength(data) } : {}), ...headers } }, (res) => {
    let t = ''; res.on('data', (c) => (t += c)); res.on('end', () => { let j = null; try { j = JSON.parse(t); } catch {} done({ status: res.statusCode, headers: res.headers, text: t, json: j }); });
  });
  r.on('error', (e) => (e.code === 'EPIPE' || e.code === 'ECONNRESET' ? done({ status: 0, headers: {}, text: '', json: null }) : no(e)));
  if (data) r.write(data); r.end();
});
const login = async (ip, ua = 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) Chrome/140 Safari/537.36') => {
  const r = await call('/api/cms/login', { body: { username, password }, ip, headers: { 'user-agent': ua } });
  return { r, cookie: (r.headers['set-cookie'] ?? []).map((c) => c.split(';')[0]).filter((c) => /=[0-9a-f]{64}$/.test(c)).at(-1) ?? '' };
};
const api = (route, body, headers) => call(`/api/cms/${route}`, { body, headers });

// 1. Signed-out visitors see only the login form, whatever the path looks like.
for (const p of ['/studio', '/studio/', '/studio/articles', '/studio/security/', '/studio/api', '/studio/api/', '/studio/seo/', '/studio/redirects/', '/%73tudio/api', '/%73tudio/api/', '/studio%2Fapi/', '//studio/api/', '/%2573tudio/api/', '/studio%2Fapi', '//studio/api', '/Studio/api', '/studio/./api', '/x/../studio/api', '/%2573tudio/api', '/studio;/api', '/studio/api?x=1', '/studio\\api']) {
  const r = await call(p, { method: 'GET' });
  check(`signed out: ${p} (${r.status})`, !/PageHeader|Signed-in devices|"keys"|ApiDocs|StudioShell|"view":"(?!login)/.test(r.text));
}
for (const x of ['x-astro-path', 'x-astro-locals', 'x-forwarded-host', 'x-original-url', 'x-rewrite-url']) {
  const r = await call('/', { method: 'GET', headers: { [x]: x === 'x-astro-locals' ? '{"studio":true}' : '/studio/api' } });
  check(`signed out: ${x} header`, !/StudioShell|ApiDocs|"view":"(?!login)/.test(r.text));
}
const HOME = (await call('/studio/', { method: 'GET' })).status === 301 ? '/studio' : '/studio/'; // the site's own slash style
const page = await call(HOME, { method: 'GET' });
check('studio headers', /frame-ancestors 'none'/.test(page.headers['content-security-policy']) && page.headers['x-frame-options'] === 'DENY' && page.headers['cache-control'] === 'no-store' && !/googletagmanager/.test(page.headers['content-security-policy']));
const HAS = (f) => existsSync(new URL(`../../src/pages/api/${f}.ts`, import.meta.url)); // some sites have no ads, comments or cron route
for (const r of ['posts', 'media', 'backup', 'ads', 'comments', 'keys', 'indexnow', 'indexing', 'security', 'seo', 'upload'].filter((r) => HAS(`cms/${r}`))) check(`signed out: /api/cms/${r} is 401`, (await api(r, { action: 'list' })).status === 401);
check('signed out: /api/mcp is 401', (await call('/api/mcp', { body: { jsonrpc: '2.0', id: 1, method: 'tools/list' } })).status === 401);
check('forged cookie is 401', (await api('posts', { action: 'list' }, { cookie: `studio_session=${'a'.repeat(64)}` })).status === 401);

// 2. Sessions are unique, revocable and end on logout.
const a = await login('198.51.100.1'), b = await login('198.51.100.2', 'Mozilla/5.0 (iPhone) Safari/605');
check('login works', a.r.status === 200 && a.cookie, JSON.stringify(a.r.json));
check('cookie flags', /HttpOnly/i.test(String(a.r.headers['set-cookie'])) && /SameSite=Lax/i.test(String(a.r.headers['set-cookie'])) && /Secure/i.test(String(a.r.headers['set-cookie'])));
check('two logins, two tokens', a.cookie !== b.cookie);
const A = { cookie: a.cookie }, B = { cookie: b.cookie };
check('signed in: studio opens', /StudioShell|"view":"dashboard"/.test((await call(HOME, { method: 'GET', headers: A })).text));
check('security lists both devices', (await api('security', { action: 'list' }, A)).json?.sessions?.length === 2);
check('logout from another site is refused', (await api('logout', {}, { ...A, origin: 'https://evil.example' })).status === 403);
check('logout works', (await api('logout', {}, B)).status === 200);
check('copied cookie is dead after logout', (await api('posts', { action: 'list' }, B)).status === 401);
const c = await login('198.51.100.3');
await api('security', { action: 'revoke-others' }, A);
check('sign out others', (await api('posts', { action: 'list' }, { cookie: c.cookie })).status === 401 && (await api('posts', { action: 'list' }, A)).status === 200);

// 3. Cross-site requests.
check('cross-site Origin is 403', (await api('posts', { action: 'list' }, { ...A, origin: 'https://evil.example' })).status === 403);
check('Origin null is 403', (await api('posts', { action: 'list' }, { ...A, origin: 'null' })).status === 403);
check('Sec-Fetch-Site cross-site is 403', (await api('posts', { action: 'list' }, { ...A, 'sec-fetch-site': 'cross-site' })).status === 403);
check('own Origin is fine', (await api('posts', { action: 'list' }, { ...A, origin: BASE, 'sec-fetch-site': 'same-origin' })).status === 200);

// 4. API keys: scope, expiry, revocation, and what no key may do.
const mk = async (o) => { const r = await api('keys', { action: 'create', name: 't', ...o }, A); return { h: { authorization: `Bearer ${r.json?.key}` }, rec: r.json?.record }; };
const w = await mk({}), ro = await mk({ scope: 'read', days: 30 });
const post = { title: 'Security test post', content: '## Hi\n\nBody text.', category: 'guides', status: 'draft' };
const saved = await api('posts', { action: 'save', post }, w.h);
check('write key saves', saved.status === 200, saved.text.slice(0, 200));
check('read key lists', (await api('posts', { action: 'list-all' }, ro.h)).status === 200);
check('read key cannot save', (await api('posts', { action: 'save', post }, ro.h)).status === 403);
check('read key cannot delete', (await api('posts', { action: 'delete', id: saved.json?.id }, ro.h)).status === 403);
check('read key cannot submit to IndexNow', (await api('indexnow', { urls: ['/'] }, ro.h)).status === 403);
const png = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', 'base64');
const form = (buf) => ({ body: Buffer.concat([Buffer.from('--polarisQaBoundary0123456789abcdef\r\nContent-Disposition: form-data; name="file"; filename="a.png"\r\nContent-Type: image/png\r\n\r\n'), buf, Buffer.from('\r\n--polarisQaBoundary0123456789abcdef--\r\n')]) });
const up = (h, buf = png) => call('/api/cms/upload', { ...form(buf), headers: { 'content-type': 'multipart/form-data; boundary=polarisQaBoundary0123456789abcdef', ...h } });
check('write key uploads', (await up(w.h)).status === 200);
check('read key cannot upload', (await up(ro.h)).status === 401);
const big = await up(w.h, Buffer.alloc(13 * 1024 * 1024));
check('13 MB upload is refused', big.status === 413 || big.status === 0, String(big.status));
for (const [r, action] of [['ads', 'save'], ['ads', 'list'], ['comments', 'list'], ['keys', 'create'], ['security', 'list']].filter(([r]) => HAS(`cms/${r}`))) check(`no key: ${r} ${action}`, (await api(r, { action, slot: { id: 1 } }, w.h)).status === 401);
for (const action of ['restore', 'delete']) check(`no key: backup ${action}`, (await api('backup', { action, id: 1 }, w.h)).status === 403);
check('write key can make a backup', (await api('backup', { action: 'full-backup' }, w.h)).status === 200);
if (HAS('cms/ads')) check('session can save ads', (await api('ads', { action: 'save', slot: { id: 1, type: 'html', html: '<b>x</b>' } }, A)).status === 200);
await api('keys', { action: 'revoke', id: w.rec?.id }, A);
check('revoked key is 401', (await api('posts', { action: 'list' }, w.h)).status === 401);

// 5. Bodies.
check('non-JSON body is 400', (await call('/api/cms/posts', { body: '[1]', headers: A })).status === 400);
const huge = await call('/api/cms/login', { body: `{"username":"${'x'.repeat(20000)}"}`, ip: '198.51.100.9' });
check('huge login body is refused', huge.status === 400 || huge.status === 0, String(huge.status));

// 6. Cron and throttle.
if (HAS('cron/daily')) check('cron without secret is 401', (await call('/api/cron/daily', { method: 'GET' })).status === 401);
if (CRON_SECRET && HAS('cron/daily')) check('cron with secret works', (await call('/api/cron/daily', { method: 'GET', headers: { authorization: `Bearer ${CRON_SECRET}` } })).status === 200);
const tries = await Promise.all(Array.from({ length: 20 }, () => call('/api/cms/login', { body: { username, password: 'nope' }, ip: '203.0.113.7' })));
const wrong = tries.filter((t) => t.status === 401).length;
check(`20 parallel guesses: ${wrong} checked, rest 429`, wrong <= 8 && tries.every((t) => t.status === 401 || t.status === 429));
check('right password from a blocked address waits too', (await login('203.0.113.7')).r.status === 429);
check('faking X-Forwarded-For on the left does not help', (await login('1.2.3.4, 203.0.113.7')).r.status === 429);
check('faking CF-Connecting-IP does not help', (await call('/api/cms/login', { body: { username, password }, ip: '203.0.113.7', headers: { 'cf-connecting-ip': '9.9.9.9' } })).status === 429);
check('another address still signs in', (await login('198.51.100.20')).r.status === 200);
const v6 = await Promise.all(Array.from({ length: 12 }, (_, i) => call('/api/cms/login', { body: { username, password: 'nope' }, ip: `2001:db8:1:1::${i + 1}` })));
check('IPv6 addresses in one /64 share a limit', v6.filter((t) => t.status === 401).length <= 8);
console.log(bad ? `\n${bad} FAILED` : '\nall passed');
process.exit(bad ? 1 : 0);
