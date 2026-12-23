// WordPress import checks: the export reader and the converter, then a whole import into a running server
// with an EMPTY throwaway database (never production), with a small "old site" that serves the pictures.
//   BASE=http://127.0.0.1:4390 ADMIN_USERNAME=… ADMIN_PASSWORD=… POLARIS_CONFIG=… node scripts/qa/polaris-import.mjs
// SITE is the website in front of it, when that is another address. The server needs POLARIS_IMPORT_HOSTS=127.0.0.1:4470 (the old site below). With PLAYWRIGHT_MODULE set, the
// admin page is used in a real browser too; SHOTS=<folder> saves pictures of it.
import { createServer } from 'node:http';
import { registerHooks } from 'node:module';
import { mkdtempSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { setTimeout as wait } from 'node:timers/promises';
import sharp from 'sharp';
import { loadConfig } from '../config.mjs';
registerHooks({ resolve(s, c, n) { try { return n(s, c); } catch (e) { if (s.startsWith('.')) return n(`${s}.ts`, c); throw e; } } });
process.env.POLARIS_SETTINGS = JSON.stringify(loadConfig(process.env.POLARIS_CONFIG));
const { readWxr, mergeExports, planImport, guessCategories, categoryPaths, importable } = await import('../../src/cms/journal/wxr.ts');
const { htmlToMarkdown, autop, firstWords } = await import('../../src/cms/journal/html-to-markdown.ts');
const { isPublicIp, fetchPublicFile } = await import('../../src/cms/studio/safe-fetch.server.ts');
const { CATEGORIES, articleHref } = await import('../../src/cms/journal/config.ts');
const BASE = process.env.BASE ?? 'http://127.0.0.1:4390';
if (!/\/\/(127\.0\.0\.1|localhost)[:/]/.test(BASE)) throw new Error('Local servers only');
const SITE = process.env.SITE ?? BASE; // the website itself answers the redirects
delete process.env.POLARIS_IMPORT_HOSTS; // for the server only: here everything private must be refused
let bad = 0;
const check = (name, ok, extra = '') => { if (!ok) bad++; console.log(`${ok ? 'ok  ' : 'FAIL'} ${name}${ok ? '' : ` ${typeof extra === 'string' ? extra : JSON.stringify(extra)}`}`); };

/* ── The old site and its export file ── */
const PORT = 4470;
const OLD = `http://127.0.0.1:${PORT}`;
const asked = [];
const hue = (n) => ({ r: 90 + n * 30, g: 120, b: 200 - n * 20 });
const old = createServer(async (req, res) => {
  asked.push(req.url);
  const u = new URL(req.url, OLD);
  if (u.pathname.endsWith('/to-inside.jpg')) return res.writeHead(302, { location: 'http://127.0.0.1:9/secret.jpg' }).end();
  if (u.pathname.endsWith('/to-meta.jpg')) return res.writeHead(302, { location: 'http://169.254.169.254/latest/meta-data' }).end();
  if (u.pathname.endsWith('/page.jpg')) return res.writeHead(200, { 'content-type': 'image/jpeg' }).end('<html>not a picture</html>');
  if (u.pathname.endsWith('/huge.jpg')) return res.writeHead(200, { 'content-type': 'image/jpeg', 'content-length': 99e6 }).end();
  // "banner-800x600.png" really is called that: the name without the size does not exist.
  if (/\/(gone(-300x200)?|banner)\.(jpg|png)$/.test(u.pathname)) return res.writeHead(404).end();
  if (/\.(jpg|png)$/.test(u.pathname)) return res.writeHead(200, { 'content-type': 'image/jpeg' }).end(await sharp({ create: { width: 900, height: 600, channels: 3, background: hue(u.pathname.length % 5) } }).jpeg().toBuffer());
  res.writeHead(404).end();
});
await new Promise((r) => old.listen(PORT, '127.0.0.1', r));

const cd = (s) => `<![CDATA[${s.replaceAll(']]>', ']]]]><![CDATA[>')}]]>`;
const UP = `${OLD}/wp-content/uploads/2019/05`;
const item = (o) => `<item><title>${cd(o.title ?? '')}</title><link>${(o.link ?? '').replace(/&/g, '&amp;')}</link><pubDate>x</pubDate><dc:creator>${cd(o.author ?? 'anna')}</dc:creator><guid isPermaLink="false">${OLD}/?p=${o.id}</guid>
<content:encoded>${cd(o.content ?? '')}</content:encoded><excerpt:encoded>${cd(o.excerpt ?? '')}</excerpt:encoded><wp:post_id>${o.id}</wp:post_id><wp:post_date>${cd(o.date ?? '2019-05-04 12:00:00')}</wp:post_date><wp:post_date_gmt>${cd(o.gmt ?? o.date ?? '2019-05-04 10:00:00')}</wp:post_date_gmt><wp:post_modified_gmt>${cd(o.modified ?? '2020-02-02 08:00:00')}</wp:post_modified_gmt>
<wp:post_name>${cd(o.slug ?? '')}</wp:post_name><wp:status>${cd(o.status ?? 'publish')}</wp:status><wp:post_parent>${o.parent ?? 0}</wp:post_parent><wp:post_type>${cd(o.type ?? 'post')}</wp:post_type><wp:post_password>${cd(o.password ?? '')}</wp:post_password>${o.file ? `<wp:attachment_url>${cd(o.file)}</wp:attachment_url>` : ''}
${(o.terms ?? []).map(([d, s, n]) => `<category domain="${d}" nicename="${s}">${cd(n)}</category>`).join('')}${Object.entries(o.meta ?? {}).map(([k, v]) => `<wp:postmeta><wp:meta_key>${cd(k)}</wp:meta_key><wp:meta_value>${cd(v)}</wp:meta_value></wp:postmeta>`).join('')}</item>`;
const firstCat = CATEGORIES[0];
const catName = Object.values(firstCat.text)[0].label;
const future = new Date(Date.now() + 9 * 864e5).toISOString().slice(0, 19).replace('T', ' ');
const ITEMS = [
  { id: 11, type: 'attachment', status: 'inherit', title: 'boat', link: `${OLD}/boat-page/`, file: `${UP}/boat.jpg`, meta: { _wp_attachment_image_alt: 'A red boat' } },
  { id: 12, type: 'attachment', status: 'inherit', title: 'pier', file: `${UP}/pier.jpg`, excerpt: 'The old pier', meta: { _wp_attachment_image_alt: 'A pier' } },
  { id: 13, type: 'wp_block', title: 'Reused', content: '<!-- wp:paragraph --><p>Reused words.</p><!-- /wp:paragraph -->' },
  { id: 21, title: 'Classic &amp; simple <em>post</em>', slug: 'classic-post', link: `${OLD}/2019/05/classic-post/`, terms: [['category', 'boats', 'Boats'], ['category', firstCat.key, catName], ['post_tag', 'sea', 'Sea &amp; sand']],
    content: `First paragraph with [a stray note] and a <a href="${OLD}/2019/06/blocks/#part">link to the next post</a>.\nSame paragraph.\n\n[caption id="x" width="300"]<a href="${UP}/boat.jpg"><img class="wp-image-11" src="${UP}/boat-300x200.jpg" alt="" /></a> Our boat[/caption]\n\n<a href="${OLD}/lost-page/">Lost page</a> and <a href="/?p=22">by number</a>, <a href="${OLD}/boat-page/">the boat</a>.\n\n[gallery ids="11,12"]\n\n[contact-form-7 id="5"]\n\n<script>document.write("x")</script><img src="${UP}/banner-800x600.png" alt="Banner" onerror="alert(1)"> <a href="javascript:alert(1)">bad</a>`,
    meta: { _thumbnail_id: '12', _yoast_wpseo_title: '%%title%% %%sep%% %%sitename%%', _yoast_wpseo_metadesc: 'A short description.', _yoast_wpseo_focuskw: 'classic post', _yoast_wpseo_canonical: `${OLD}/2019/05/classic-post/` } },
  { id: 22, title: 'Blocks', slug: 'blocks', link: `${OLD}/2019/06/blocks/`, author: 'bob', modified: '2021-03-03 03:03:03', terms: [['category', firstCat.key, catName]],
    content: `<!-- wp:heading --><h2 class="wp-block-heading" id="part">A part</h2><!-- /wp:heading -->\n<!-- wp:image {"id":11} --><figure class="wp-block-image"><img src="${UP}/boat-1024x683.jpg" alt="Boat again" class="wp-image-11"/></figure><!-- /wp:image -->\n<!-- wp:block {"ref":13} /-->\n<!-- wp:code --><pre class="wp-block-code"><code>[not a shortcode x="1"] &lt;b&gt;</code></pre><!-- /wp:code -->\n<!-- wp:image --><figure class="wp-block-image"><img src="${UP}/gone-300x200.jpg" alt="Gone"/></figure><!-- /wp:image -->\n<!-- wp:latest-posts /-->`,
    meta: { rank_math_title: '%title% %unknown_thing%', rank_math_focus_keyword: 'blocks,second', rank_math_robots: 'a:1:{i:0;s:7:"noindex";}' } },
  { id: 23, title: 'Private one', slug: 'private-one', status: 'private', link: `${OLD}/private-one/`, content: 'Secret.' },
  { id: 24, title: 'With a password', slug: 'with-a-password', password: 'pw', link: `${OLD}/pw/`, content: 'Hidden.' },
  { id: 25, title: 'Coming soon', slug: 'coming-soon', status: 'future', date: future, link: `${OLD}/?p=25`, content: 'Later.' },
  { id: 26, title: 'Draft', status: 'draft', date: '0000-00-00 00:00:00', link: `${OLD}/?p=26`, content: 'Not ready.' },
  { id: 27, title: 'Zażółć gęślą', slug: '%C5%BC%C3%B3%C5%82w', link: `${OLD}/2019/07/%C5%BC%C3%B3%C5%82w/`, content: 'Polish.' },
  { id: 28, title: 'Binned', slug: 'binned__trashed', status: 'trash', content: 'x' },
  { id: 31, type: 'page', title: 'About', slug: 'blocks', link: `${OLD}/about/`, content: 'About us.' },
  { id: 41, type: 'product', title: 'A thing', slug: 'thing', content: 'x' },
];
const xml = (items, extra = '') => `<?xml version="1.0" encoding="UTF-8" ?>\n<!-- generator -->\n<rss version="2.0"><channel><title>Old &amp; Co</title><link>${OLD}</link>${extra}<wp:wxr_version>1.2</wp:wxr_version><wp:base_blog_url>${OLD}</wp:base_blog_url>
<wp:author><wp:author_id>1</wp:author_id><wp:author_login>${cd('anna')}</wp:author_login><wp:author_display_name>${cd('Anna Nowak')}</wp:author_display_name></wp:author>
<wp:category><wp:term_id>3</wp:term_id><wp:category_nicename>${cd(firstCat.key)}</wp:category_nicename><wp:category_parent>${cd('boats')}</wp:category_parent><wp:cat_name>${cd(catName)}</wp:cat_name></wp:category><wp:category><wp:term_id>4</wp:term_id><wp:category_nicename>${cd('boats')}</wp:category_nicename><wp:category_parent></wp:category_parent><wp:cat_name>${cd('Boats')}</wp:cat_name></wp:category>
${items.map(item).join('\n')}</channel></rss>`;
const FILE = xml(ITEMS);

/* ── Reader and plan ── */
const wp = readWxr(FILE);
const fails = (fn) => { try { fn(); return ''; } catch (e) { return e.message; } };
check('reads the site, authors and items', wp.title === 'Old & Co' && wp.url === OLD && wp.authors.anna === 'Anna Nowak' && wp.items.length === ITEMS.length, [wp.title, wp.items.length]);
check('CDATA that contains its own end', readWxr(xml([{ id: 1, title: 'x', content: 'a ]]> b' }])).items[0].content === 'a ]]> b');
check('control characters do not stop it', readWxr(xml([{ id: 1, title: 'x', content: 'a\u0008b' }])).items[0].content === 'ab');
check('a cut-off file is refused', /too early|cut off/.test(fails(() => readWxr(FILE.slice(0, -40)))) && /cut off/.test(fails(() => readWxr(FILE.slice(0, FILE.indexOf('First paragraph') + 5)))));
check('other files are refused', /not a WordPress/.test(fails(() => readWxr('<html></html>'))) && /not a WordPress/.test(fails(() => readWxr('<rss><channel></channel></rss>'))));
check('entities of a DTD are never expanded', !JSON.stringify(readWxr(FILE.replace('<rss', '<!DOCTYPE rss [<!ENTITY x SYSTEM "file:///etc/passwd">]><rss').replace('Not ready.', '&x;'))).includes('root:'));
check('two parts become one site', mergeExports([wp, readWxr(xml([{ id: 99, title: 'More', content: 'x' }]))]).items.length === ITEMS.length + 1 && /different sites/.test(fails(() => mergeExports([wp, { ...wp, url: 'https://b.test' }]))));
const cats = guessCategories(wp);
check('categories are matched by name', cats[firstCat.key] === firstCat.key && cats.boats === 'tag', cats);
const opt = { lang: 'en', categories: cats, fallbackCategory: CATEGORIES.at(-1).key, allDrafts: false, pages: true, keepAuthors: true };
const plan = planImport(wp, opt);
const by = (id) => plan.find((p) => p.wpId === id);
check('bin, revisions and plugin types stay out', plan.map((p) => p.wpId).join() === '21,22,23,24,25,26,27,31' && importable(wp, false).length === 7, plan.map((p) => p.wpId));
check('states', ['published', 'published', 'draft', 'draft', 'scheduled', 'draft', 'published'].join() === [21, 22, 23, 24, 25, 26, 27].map((i) => by(i).status).join());
check('addresses: decoded, from the title, never twice', by(27).slug === 'zolw' && by(26).slug === 'draft' && by(31).slug === 'blocks-2' && by(31).notes.length === 1, [by(27).slug, by(26).slug, by(31).slug]);
check('SEO fields', by(21).seoTitle === 'Classic & simple post | Old & Co' && by(21).canonicalUrl === '' && by(21).focusKeyword === 'classic post' && by(22).seoTitle === '' && by(22).noindex && by(22).focusKeyword === 'blocks', by(21));
check('tags, author, no invented author name', by(21).tags.join() === 'Sea & sand,Boats' && by(21).author === 'Anna Nowak' && by(22).author === 'bob');
check('reusable block is filled in', by(22).content.includes('Reused words.'));
check('posts that were never public have no old address', !by(23).oldUrl && !by(24).oldUrl && !by(26).oldUrl && by(21).oldUrl);
check('everything as drafts keeps the redirect', planImport(wp, { ...opt, allDrafts: true }).every((p) => p.status === 'draft') && planImport(wp, { ...opt, allDrafts: true })[0].oldUrl);

/* ── Converter ── */
const md = (h, o) => htmlToMarkdown(h, o).markdown;
check('classic paragraphs and breaks', autop('a\nb\n\nc') === '<p>a<br>b</p>\n<p>c</p>' && md('a<br><br>b') === 'a\n\nb', autop('a\nb\n\nc'));
check('lists, quotes and code', md('<ul>\n<li>a\n<ul>\n<li>b</li>\n</ul>\n</li>\n</ul>') === '- a\n  - b' && md('<blockquote>a\n\nb</blockquote>') === '> a\n>\n> b' && md('<pre>a\n\n[x y="1"]</pre>') === '```\na\n\n[x y="1"]\n```', md('<ul>\n<li>a\n<ul>\n<li>b</li>\n</ul>\n</li>\n</ul>'));
check('bold with a space inside', md('<p><b>a </b>b <strong> </strong>c</p>') === '**a** b c', md('<p><b>a </b>b <strong> </strong>c</p>'));
check('nothing runs', !/script|onerror|javascript|iframe|<img/i.test(md('<p onclick="x()">a</p><script>x</script><a href=" javascript:x">b</a><iframe src="javascript:x"></iframe><svg onload=x></svg><img src=x onerror=y>')));
check('table without a header row', md('<table><tr><td>A</td><td>B</td></tr><tr><td>1</td><td>2</td></tr></table>') === '| A | B |\n| - | - |\n| 1 | 2 |');
check('video links', md('<iframe src="//www.youtube-nocookie.com/embed/dQw4w9WgXcQ?rel=0"></iframe>') === '[Watch the video on YouTube](https://www.youtube.com/watch?v=dQw4w9WgXcQ)');
check('older galleries are pictures, not a list', md('<ul class="blocks-gallery-grid"><li><figure><a href="/x"><img src="/a.jpg" alt="A"></a></figure></li><li><figure><img src="/b.jpg" alt="B"><figcaption>C</figcaption></figure></li></ul>', { link: () => null }) === '![A](/a.jpg)\n\n![B](/b.jpg "C")', md('<ul class="blocks-gallery-grid"><li><figure><a href="/x"><img src="/a.jpg" alt="A"></a></figure></li></ul>', { link: () => null }));
check('footnotes', /a\[\^1\]\n\n\[\^1\]: Note/.test(md('<!-- wp:paragraph --><p>a<sup data-fn="q" class="fn"><a href="#q">1</a></sup></p><!-- /wp:paragraph -->', { footnotes: '[{"id":"q","content":"Note"}]' })));
check('paid and nofollow links keep their mark', md('<a rel="sponsored" href="https://a.test/">a</a>') === '[a](https://a.test/ "sponsored")');
check('lost parts are named', htmlToMarkdown('[contact-form-7 id="1"] [1] [sic]').notes.join().includes('contact-form-7') && md('[1] [sic]') === '\\[1] \\[sic]', md('[1] [sic]'));
check('opening words', firstWords('* **a**\n* b\n\nReal words.') === 'Real words.' && firstWords(`![x](/a.png)\n\n## H\n\nOne [two](/x). ${'Word word word. '.repeat(20)}`).startsWith('One two. Word') && firstWords('x '.repeat(200)).length <= 181);
const long = '<div>'.repeat(3000) + 'a' + '</div>'.repeat(3000);
const t0 = Date.now();
check('strange input ends quickly', typeof fails(() => md(long)) === 'string' && typeof fails(() => md('[a b="'.repeat(20000))) === 'string' && typeof fails(() => md('<'.repeat(50000))) === 'string' && Date.now() - t0 < 8000, `${Date.now() - t0} ms`);

/* ── Downloads ── */
check('private addresses', ['127.0.0.1', '10.1.1.1', '172.20.0.1', '192.168.1.1', '169.254.169.254', '100.100.0.1', '0.0.0.0', '::1', '::ffff:127.0.0.1', '::ffff:7f00:1', 'fe80::1', 'fd00::1', '64:ff9b::7f00:1', '2002:7f00:1::', '224.0.0.1'].every((ip) => !isPublicIp(ip)) && ['1.1.1.1', '93.184.216.34', '2606:4700::1111'].every(isPublicIp));
const refused = async (u) => fetchPublicFile(u, { maxBytes: 1e6, timeoutMs: 4000 }).then(() => 'LOADED', (e) => e.message);
for (const u of [`${OLD}/a.jpg`, 'http://localhost/a.jpg', 'http://[::1]/a.jpg', 'http://2130706433/a.jpg', 'http://0x7f.1/a.jpg', 'file:///etc/passwd', 'http://a:b@example.com/', 'http://example.com:8080/']) { const r = await refused(u); check(`refuses ${u}`, r === 'The address is not a public website', r); }

/* ── A whole import through the API ── */
const post = async (p, body, h = {}) => { const r = await fetch(BASE + p, { method: 'POST', headers: { 'content-type': 'application/json', 'x-forwarded-for': '198.51.100.150', ...h }, body: JSON.stringify(body) }); const t = await r.text(); let j = null; try { j = JSON.parse(t); } catch {} return { status: r.status, json: j, text: t }; };
const login = await fetch(`${BASE}/api/cms/login`, { method: 'POST', headers: { 'x-forwarded-for': '198.51.100.151' }, body: JSON.stringify({ username: process.env.ADMIN_USERNAME, password: process.env.ADMIN_PASSWORD }) });
const session = login.headers.get('set-cookie')?.match(/studio_session=[0-9a-f]{64}/)?.[0] ?? '';
const A = { cookie: session };
const key = { authorization: `Bearer ${(await post('/api/cms/keys', { action: 'create', name: 'w', scope: 'write' }, A)).json.key}` };
const imp = (body, h = A) => post('/api/cms/import', body, h);
check('only a signed-in admin', (await imp({ action: 'taken' }, {})).status === 401 && (await imp({ action: 'taken' }, key)).status === 401 && (await imp({ action: 'taken' }, { ...A, origin: 'https://evil.test' })).status === 403);
check('starts with a snapshot', (await imp({ action: 'start' })).json?.ok === true && (await post('/api/cms/backup', { action: 'list', type: 'manual' }, A)).json.backups.length === 1);
check('bad input is a clear no', (await imp({ action: 'save', post: { title: 'x' } })).status === 400 && (await imp({ action: 'nope' })).status === 400);

const run = async (list, o = {}) => {
  const out = {};
  for (const p of list) {
    const { pictures } = (await imp({ action: 'pictures', post: p })).json;
    for (const pic of pictures) await imp({ action: 'picture', ...pic, siteUrl: p.siteUrl, from: '' });
    out[p.wpId] = (await imp({ action: 'save', post: p, replace: false, redirects: true, ...o })).json;
  }
  return out;
};
const res = await run(plan);
check('all posts saved', Object.values(res).every((r) => r.result === 'added'), res);
const get = async (id) => (await post('/api/cms/posts', { action: 'get', id }, A)).json.post;
const a = await get(res[21].id), b = await get(res[22].id);
check('title, category, tags, author', a.title === 'Classic & simple post' && a.category === firstCat.key && a.tags.join() === 'Sea & sand,Boats' && a.authorName === 'Anna Nowak' && a.authorBio === '', [a.title, a.category, a.tags, a.authorName, a.authorBio]);
check('dates are the old ones', a.publishedAt === '2019-05-04T10:00:00.000Z' && a.updatedAt === '2020-02-02T08:00:00.000Z' && a.createdAt === a.publishedAt, [a.publishedAt, a.updatedAt, a.createdAt]);
check('links go to the new addresses', a.content.includes(`(${articleHref('blocks', 'en')}#part)`) && a.content.includes(`[by number](${articleHref('blocks', 'en')}), the boat.`), a.content);
check('pictures live here now', (a.content.match(/\/media\/[0-9a-f-]{36}\//g) ?? []).length === 4 && a.featuredImage.startsWith('/media/') && a.featuredImageAlt === 'A pier' && !a.content.includes('/uploads/'), a.content);
check('caption and alt text', /!\[A red boat\]\(\/media\/[^ ]+ "Our boat"\)/.test(a.content), a.content);
const id = (s) => s.match(/boat\.webp/) && s.match(/\/media\/([0-9a-f-]{36})\/boat\.webp/)[1];
check('one picture is stored once, at full size', id(a.content) === id(b.content) && asked.filter((x) => x.includes('/boat.jpg')).length === 1 && !asked.some((x) => /boat-\d/.test(x)), asked);
check('a real "-800x600" name still loads', asked.some((x) => x.endsWith('/banner-800x600.png')) && /banner\.webp|banner-800x600\.webp/.test(a.content), a.content);
check('what is missing is said', res[21].notes.join().includes('contact-form-7') && res[21].notes.join().includes('1 link to the old site') && res[22].notes.join().includes('gone.jpg') && b.content.includes(`${UP}/gone-300x200.jpg`) && res[22].notes.join().includes('latest-posts'), [res[21].notes, res[22].notes]);
check('code is untouched', b.content.includes('[not a shortcode x="1"] <b>'), b.content);
check('scheduled stays scheduled', (await get(res[25].id)).status === 'scheduled');
const hop = async (p) => { const r = await fetch(SITE + p, { redirect: 'manual' }); return `${r.status} ${r.headers.get('location') ?? ''}`; };
const reds = (await post('/api/cms/seo', { action: 'redirects' }, A)).json.redirects;
const to = (p) => reds.find((r) => r.fromPath === p)?.toUrl;
check('old addresses redirect', to('/2019/05/classic-post') === articleHref('classic-post', 'en') && to('/2019/07/żółw') === articleHref('zolw', 'en') && !to('/private-one'), reds.map((r) => r.fromPath));
check('and answer 301', /^301 /.test(await hop('/2019/05/Classic-Post/')) && /^301 /.test(await hop('/2019/07/%C5%BC%C3%B3%C5%82w/')), await hop('/2019/05/classic-post/'));
const catList = categoryPaths(wp, opt);
check('category pages', (await imp({ action: 'categories', list: catList })).json.redirects === 1 && catList[0].path === `/category/boats/${firstCat.key}`, catList);

const again = await run([by(21), by(22)]);
check('second run leaves them alone', Object.values(again).every((r) => r.result === 'skipped'));
const before = asked.length;
await post('/api/cms/seo', { action: 'add-redirect', from: '/2019/06/blocks', to: '/somewhere', code: 301 }, A);
await post('/api/cms/posts', { action: 'save', post: { ...a, isPillar: true, summary: ['Kept'], content: 'Changed' } }, A);
const rep = await run([by(21), by(22)], { replace: true });
const a2 = await get(res[21].id);
check('replace: same article, new text, own settings kept', rep[21].result === 'replaced' && a2.content === a.content && a2.isPillar && a2.summary[0] === 'Kept' && a2.updatedAt === a.updatedAt, a2);
check('replace copies no picture twice', asked.slice(before).every((x) => /gone/.test(x)), asked.slice(before));
check('a redirect made by hand wins', (await post('/api/cms/seo', { action: 'redirects' }, A)).json.redirects.find((r) => r.fromPath === '/2019/06/blocks').toUrl === '/somewhere' && rep[22].notes.join().includes('already has a redirect'));
const pic = (src, o = {}) => imp({ action: 'picture', src, alt: '', siteUrl: OLD, from: '', ...o }).then((r) => r.json);
for (const [n, re] of [['to-inside.jpg', /not a public/], ['to-meta.jpg', /not a public/], ['page.jpg', /Only image/], ['huge.jpg', /too large/], ['gone.jpg', /no longer/]]) { const r = await pic(`${UP}/${n}`); check(`picture ${n}`, re.test(r.error), r); }
check('picture from an inside address', /not a public/.test((await pic('http://127.0.0.1:4413/healthz')).error) && /not a public/.test((await pic('http://169.254.169.254/x.png')).error));
check('old site at a new address', (await pic('https://moved.test/wp-content/uploads/new.jpg', { siteUrl: 'https://moved.test', from: OLD })).ok === true);
check('long text is refused, not cut', /longer than/.test((await imp({ action: 'save', post: { ...by(26), slug: 'long', content: 'word '.repeat(21000) } })).json.notes[0]));

/* ── The admin page in a browser ── */
if (process.env.PLAYWRIGHT_MODULE) {
  const { chromium } = await import(process.env.PLAYWRIGHT_MODULE).then((m) => m.default ?? m);
  const dir = mkdtempSync(join(tmpdir(), 'wp-'));
  const more = [...ITEMS, ...Array.from({ length: 12 }, (_, i) => ({ id: 200 + i, title: `Harbour note ${i + 1}`, slug: `harbour-note-${i + 1}`, link: `${OLD}/2020/01/harbour-note-${i + 1}/`, date: `2020-01-${10 + i} 09:00:00`, terms: [['category', 'boats', 'Boats']], content: `Note ${i}.\n\n<img src="${UP}/n${i}-300x200.jpg" alt="Note ${i}">` }))];
  writeFileSync(join(dir, 'old-site.xml'), xml(more));
  writeFileSync(join(dir, 'wrong.xml'), '<html></html>');
  const browser = await chromium.launch();
  const ctx = await browser.newContext({ viewport: { width: 1280, height: 900 }, deviceScaleFactor: 2 });
  await ctx.addCookies([{ name: 'studio_session', value: session.split('=')[1], url: BASE }]);
  const page = await ctx.newPage();
  const errors = [];
  page.on('pageerror', (e) => errors.push(e.message));
  page.on('console', (m) => m.type() === 'error' && errors.push(m.text()));
  const shot = async (n, w = 1280) => { if (process.env.SHOTS) { await page.setViewportSize({ width: w, height: 900 }); await wait(250); await page.screenshot({ path: join(process.env.SHOTS, `import-${n}.png`), fullPage: w < 600 }); } const over = await page.evaluate(() => document.documentElement.scrollWidth - innerWidth); check(`no sideways scroll: ${n}`, over <= 0, String(over)); };
  await page.goto(`${BASE}/studio/import`);
  await page.setInputFiles('#wp-file', join(dir, 'wrong.xml'));
  await page.waitForSelector('[role=alert]');
  check('page: a wrong file is explained', /not a WordPress/.test(await page.textContent('[role=alert]')));
  await shot('file'); await shot('file-phone', 390);
  await page.setInputFiles('#wp-file', join(dir, 'old-site.xml'));
  await page.waitForSelector('text=What to bring over');
  await shot('review-phone', 390); await shot('review');
  check('page: counts what is new', (await page.textContent('button:has-text("Import 1")')).includes('Import 12 items'), await page.textContent('main').catch(() => ''));
  await page.click('button:has-text("Import 12 items")');
  await page.waitForSelector('progress'); await shot('running');
  await page.waitForSelector('text=The import is finished', { timeout: 60000 });
  await shot('done'); await shot('done-phone', 390);
  check('page: 12 added', /Added\s*12/.test(await page.textContent('body')));
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.click('button:has-text("Run it again")');
  await page.waitForSelector('text=Nothing new to import');
  await page.click('button:has-text("Replace them")'); await wait(100);
  await page.click('button:has-text("Import 19 items")');
  await page.waitForSelector('progress'); await page.click('button:has-text("Stop")');
  await page.waitForSelector('text=The import was stopped', { timeout: 30000 });
  check('page: stop stops', /left\. Run it again/.test(await page.textContent('body')));
  await shot('stopped');
  check('page: no errors in the console', !errors.length, errors);
  await browser.close();
}
old.close();
console.log(bad ? `\n${bad} failed` : '\nAll import checks passed');
process.exit(bad ? 1 : 0);
