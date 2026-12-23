// Polaris SEO checks: pure logic, then redirects, search settings, Markdown copies and MCP on a running
// server with an EMPTY throwaway database (never production). Same variables as polaris-security.mjs.
import { registerHooks } from 'node:module';
registerHooks({ resolve(s, c, n) { try { return n(s, c); } catch (e) { if (s.startsWith('.')) return n(`${s}.ts`, c); throw e; } } });
const { adviseArticle, auditSite } = await import('../../src/cms/journal/seo-advice.ts');
const { searchInsights } = await import('../../src/cms/journal/search-insights.ts');
const BASE = process.env.BASE ?? 'http://127.0.0.1:4390';
if (!/\/\/(127\.0\.0\.1|localhost)[:/]/.test(BASE)) throw new Error('Local servers only');
let bad = 0;
const check = (name, ok, extra = '') => { if (!ok) bad++; console.log(`${ok ? 'ok  ' : 'FAIL'} ${name}${ok ? '' : ` ${typeof extra === 'string' ? extra : JSON.stringify(extra)}`}`); };

// Advice on one text.
const ids = (c, o = {}) => adviseArticle({ title: 'A normal title for this article', content: c, focusKeyword: 'flood map', ...o }).map((a) => a.id);
const filler = (n) => Array.from({ length: n }, () => 'word').join(' ');
check('clean short text has no advice', ids('## One\n\nShort answer.').length === 0, ids('## One\n\nShort answer.'));
check('finds # heading and level jump', ids('# Top\n\nText\n\n#### Deep\n\nText').join().includes('h1-in-body') && ids('## A\n\n#### Deep').includes('heading-skip'));
check('ignores # inside code', !ids('## A\n\n```\n# comment\n```').includes('h1-in-body'));
check('answer first', ids(`## Q\n\n${filler(90)}`).includes('answer-first') && !ids(`## Q\n\n${filler(45)}`).includes('answer-first'));
check('vague link and missing alt', ['vague-anchor', 'missing-alt'].every((i) => ids('See [here](/x) ![](/a.webp)').includes(i)));

// The whole blog.
const art = (id, o) => ({ id, slug: `p${id}`, title: `Title ${id}`, metaDescription: `Desc ${id}`, focusKeyword: `kw ${id}`, content: '', status: 'published', publishedAt: '2026-01-01T00:00:00Z', updatedAt: new Date().toISOString(), isPillar: false, pillarId: null, featuredImage: 'x', seoScore: 90, ...o });
const site = auditSite([
  art(1, { content: '[a](/blog/p2/) [b](/blog/nope) [c](/blog/p5) [d](https://example.com/blog/p3#x)', focusKeyword: 'same' }),
  art(2, { focusKeyword: 'Same ', content: '[x](/blog/p1) [o](/blog/old)', pillarId: 3 }),
  art(3, { isPillar: true }), art(4, { noindex: true, focusKeyword: 'same' }), art(5, { status: 'draft' }),
], { host: 'example.com', redirected: new Set(['/blog/old']) });
const issue = (id) => site.issues.find((i) => i.id === id)?.articles.map((a) => a.id).join() ?? '';
check('competing keyword skips noindex', issue('same-keyword') === '1,2', issue('same-keyword'));
check('broken, early and redirected links', issue('broken-links') === '1' && issue('early-links') === '1' && issue('redirect-links') === '2', site.issues);
check('no orphans when all are linked', issue('orphans') === '', issue('orphans'));
check('support without a pillar link', issue('cluster-unlinked') === '2');
check('empty blog is healthy', auditSite([]).health === 100);

// Search Console rows to jobs.
const P = 'https://example.com/blog/a/', Q = 'https://example.com/blog/b/';
const row = (page, query, clicks, impressions, position) => ({ page, query, clicks, impressions, position });
const jobs = searchInsights([row(P, 'flood map', 5, 1000, 8), row(P, 'flood insurance', 2, 400, 9), row(P, 'river level', 3, 900, 1.2), row(P, 'tiny', 0, 10, 8), row(P, 'both', 1, 100, 6), row(Q, 'both', 1, 90, 9)], [row(Q, 'x', 50, 500, 3)], (p) => (p === P ? 'Flood map, river level and both' : 'both'));
const has = (kind, query) => jobs.some((j) => j.kind === kind && j.query === query);
check('jobs by kind', has('near-top', 'flood map') && has('not-covered', 'flood insurance') && has('low-ctr', 'river level') && has('split', 'both') && has('falling', ''), jobs.map((j) => [j.kind, j.query]));
check('small searches are left out, biggest gain first', !jobs.some((j) => j.query === 'tiny') && jobs.every((j, i) => !i || jobs[i - 1].gain >= j.gain));

// Server.
const BLOG = process.env.BLOG ?? '/blog'; // where this site keeps its articles
const SLASH = process.env.SLASH === 'no' ? '' : '/'; // how this site writes its addresses
const get = (p, h = {}) => fetch(BASE + p, { redirect: 'manual', headers: h });
const post = async (p, body, h = {}) => { const r = await fetch(BASE + p, { method: 'POST', headers: { 'content-type': 'application/json', 'x-forwarded-for': '198.51.100.140', ...h }, body: JSON.stringify(body) }); const t = await r.text(); let j = null; try { j = JSON.parse(t); } catch {} return { status: r.status, json: j, text: t }; };
const login = await fetch(`${BASE}/api/cms/login`, { method: 'POST', headers: { 'x-forwarded-for': '198.51.100.141' }, body: JSON.stringify({ username: process.env.ADMIN_USERNAME, password: process.env.ADMIN_PASSWORD }) });
const A = { cookie: login.headers.get('set-cookie')?.match(/studio_session=[0-9a-f]{64}/)?.[0] ?? '' };
const key = async (scope) => ({ authorization: `Bearer ${(await post('/api/cms/keys', { action: 'create', name: scope, scope }, A)).json.key}` });
const W = await key('write'), R = await key('read');
const tag = Date.now().toString(36);
const rpc = (method, params, h = W, id = 1) => post('/api/mcp', { jsonrpc: '2.0', id, method, params }, h);
const tool = async (name, args = {}, h = W) => { const r = await rpc('tools/call', { name, arguments: args }, h); const c = r.json?.result; let v = c?.content?.[0]?.text; try { v = JSON.parse(v); } catch {} return { v, isError: c?.isError === true, rpcError: r.json?.error }; };

check('MCP needs a key', (await rpc('initialize', {}, {})).status === 401 && (await rpc('initialize', {}, A)).status === 401);
const init = await rpc('initialize', { protocolVersion: '2025-06-18' });
check('MCP initialize', init.json?.result?.protocolVersion === '2025-06-18' && init.json.result.capabilities.tools, init.text);
check('MCP notification is 202', (await post('/api/mcp', { jsonrpc: '2.0', method: 'notifications/initialized' }, W)).status === 202);
check('MCP GET is 405', (await get('/api/mcp')).status === 405);
const names = async (h) => (await rpc('tools/list', {}, h)).json.result.tools.map((t) => t.name);
check('read key sees no write tools', !(await names(R)).some((n) => /save|set_|add_/.test(n)) && (await names(W)).includes('save_article'), await names(R));
check('read key cannot call one', (await tool('save_article', { title: 'x' }, R)).rpcError?.message === 'This API key is read-only');
const made = await tool('save_article', { title: `Old name </script><script>y</script> ${tag}`, slug: `old-${tag}`, content: '## One\n\nBody text here.\n\n![Infographic: one](/media/1.webp)\n\n![Two](/media/2.webp)\n\n![Three](/media/3.webp)', featuredImage: '/media/a-featured.webp', focusKeyword: `kw ${tag}`, excerpt: 'Card text' });
check('agent creates a draft and gets advice', made.v?.status === 'draft' && made.v.seo.failedChecks.length > 0, made);
const id = made.v?.id;
await tool('save_article', { id, seoTitle: `Search </title><script>x</script> ${tag}` });
const full = (await tool('get_article', { id })).v.article;
check('partial save keeps other fields', full.excerpt === 'Card text' && full.seoTitle.startsWith('Search'), full);
check('agent publishes', (await tool('set_status', { id, status: 'published' })).v?.live === true);
check('bad arguments explain themselves', (await tool('get_article', { id: 999999 })).isError && (await tool('get_article', {})).v === 'Missing: id');
for (const t of ['site_guide', 'list_articles', 'audit_site', 'search_opportunities', 'list_redirects']) check(`tool ${t}`, !(await tool(t, {}, R)).isError);
check('tool suggest_links', Array.isArray((await tool('suggest_links', { id }, R)).v?.suggestions));

let html = await (await get(`${BLOG}/old-${tag}${SLASH}`)).text();
check('search title is used and escaped', html.includes('<title>Search &lt;/title') && !html.replace(/="[^"]*"/g, '').includes('<script>x</script>'));
check('title cannot break out of JSON-LD', html.includes('\\u003c/script>') && !html.replace(/="[^"]*"/g, '').includes('<script>y</script>'));
const md = await get(`${BLOG}/old-${tag}.md`);
check('Markdown copy', md.status === 200 && /text\/markdown/.test(md.headers.get('content-type')) && /^noindex/.test(md.headers.get('x-robots-tag')) && /rel="canonical"/.test(md.headers.get('link')) && (await md.text()).startsWith('# Old name'), String(md.status));

// Slug change → 301, no chains, no loops.
await tool('save_article', { id, slug: `mid-${tag}` });
await tool('save_article', { id, slug: `new-${tag}` });
const loc = async (p) => { const r = await get(p); return `${r.status} ${r.headers.get('location') ?? ''}`; };
check('old slug goes straight to the newest', (await loc(`${BLOG}/old-${tag}${SLASH}?a=1`)) === `301 ${BLOG}/new-${tag}${SLASH}?a=1`, await loc(`${BLOG}/old-${tag}${SLASH}`));
check('middle slug too', (await loc(`${BLOG}/mid-${tag}${SLASH}`)) === `301 ${BLOG}/new-${tag}${SLASH}`);
await tool('save_article', { id, slug: `old-${tag}` });
check('moving back leaves no loop', (await get(`${BLOG}/old-${tag}${SLASH}`)).status === 200 && (await loc(`${BLOG}/new-${tag}${SLASH}`)) === `301 ${BLOG}/old-${tag}${SLASH}`);
const add = (o) => post('/api/cms/seo', { action: 'add-redirect', ...o }, W);
check('bad redirects are refused', (await Promise.all([add({ from: '/studio/x', to: '/' }), add({ from: '/a', to: '/a/' }), add({ from: '/a', to: '//evil.example' }), add({ from: '/a', to: 'javascript:alert(1)' }), add({ from: 'https://evil.example/a', to: '/' })])).every((r) => r.status === 400));
check('read key cannot add a redirect', (await post('/api/cms/seo', { action: 'add-redirect', from: '/a', to: '/b' }, R)).status === 403);
await add({ from: `${BLOG}/gone-${tag}`, code: 410 });
check('410 for removed pages', (await get(`${BLOG}/gone-${tag}${SLASH}`)).status === 410);
const WHOLE = process.env.REDIRECTS !== 'blog'; // 'blog' when the site's web server keeps other pages to itself
const TO = process.env.STATIC_PAGE ?? '/about/';
const outside = await add({ from: `/top-${tag}`, to: TO });
if (WHOLE) check('redirect outside the blog', (await loc(`/top-${tag}${SLASH}`)) === `301 ${TO}`, await loc(`/top-${tag}${SLASH}`));
else check('redirect outside the blog is refused', outside.status === 400, outside);
await get(`${BLOG}/missing-${tag}${SLASH}`, { referer: 'https://ref.example/p?email=a@b.c' });
await get(`/nowhere-${tag}${SLASH}`);
await new Promise((r) => setTimeout(r, 300));
const lists = (await post('/api/cms/seo', { action: 'redirects' }, R)).json;
const miss = lists.missing.find((m) => m.path === `${BLOG}/missing-${tag}`);
check('missing page is logged without the query', miss?.referrer === 'https://ref.example/p', miss);
if (WHOLE) check('missing page outside the blog is logged', lists.missing.some((m) => m.path === `/nowhere-${tag}`));

await tool('save_article', { id, noindex: true, canonicalUrl: 'https://example.org/original' });
html = await (await get(`${BLOG}/old-${tag}${SLASH}`)).text();
check('noindex and canonical', /name="robots" content="noindex/.test(html) && html.includes('rel="canonical" href="https://example.org/original"'));
check('noindex article has no Markdown copy', (await get(`${BLOG}/old-${tag}.md`)).status === 404);
const older = await post('/api/cms/posts', { action: 'save', post: { id, title: 'Old script', slug: `old-${tag}`, content: 'x', status: 'draft' } }, W);
const kept = (await post('/api/cms/posts', { action: 'get', id }, W)).json.post;
check('older scripts cannot reset search settings', older.status === 200 && kept.noindex === true && kept.canonicalUrl === 'https://example.org/original', kept);
for (const p of ['seo', 'search', 'redirects', 'security', 'articles', `articles/${id}`]) check(`admin page /studio/${p}`, (await get(`/studio/${p}`, A)).status === 200);
console.log(bad ? `\n${bad} FAILED` : '\nall passed');
process.exit(bad ? 1 : 0);
