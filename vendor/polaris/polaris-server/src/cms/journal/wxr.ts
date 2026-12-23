/**
 * Reads a WordPress export file (Tools → Export, "WXR") and plans the import. Pure and client-safe: the
 * admin's browser reads the file, so its size never meets a server limit, and sends one post at a time.
 * The reader knows only tags, CDATA and the five XML entities. It has no DTDs or external entities, so a
 * hostile file has nothing to work with, and stray control characters (common in old exports) do not stop it.
 */
import { BLOG_LANGS, CATEGORIES, articleHref, categoryHref, isBlogLang, slugify } from "./config";

export interface WpTerm { domain: string; slug: string; name: string }
export interface WpItem {
  id: number;
  type: string;
  title: string;
  link: string;
  slug: string;
  status: string;
  /** ISO times in UTC, or null when WordPress has none (drafts). */
  date: string | null;
  modified: string | null;
  content: string;
  excerpt: string;
  author: string;
  password: boolean;
  parent: number;
  fileUrl: string;
  terms: WpTerm[];
  meta: Record<string, string>;
}
export interface WpExport {
  title: string;
  url: string;
  authors: Record<string, string>;
  /** Categories by slug. */
  categories: Record<string, { id: number; name: string; parent: string }>;
  items: WpItem[];
}
export class WxrError extends Error {}

/* ── Reading ───────────────────────────────────────────────────────── */

const META = /^(_thumbnail_id|_wp_attachment_image_alt|footnotes|_yoast_wpseo_(title|metadesc|focuskw|canonical|meta-robots-noindex|primary_category)|rank_math_(title|description|focus_keyword|robots|canonical_url|primary_category)|_aioseo_(title|description)|_seopress_(titles_title|titles_desc|analysis_target_kw|robots_index|robots_canonical|robots_primary_cat))$/;
const ENTITY: Record<string, string> = { amp: "&", lt: "<", gt: ">", quot: '"', apos: "'" };
const char = (n: number) => (n > 0 && n <= 0x10ffff ? String.fromCodePoint(n) : "");
const decode = (s: string) =>
  s.includes("&") ? s.replace(/&(?:#x([0-9a-f]{1,6})|#(\d{1,7})|(amp|lt|gt|quot|apos));/gi, (_, hex, dec, name) => (hex ? char(parseInt(hex, 16)) : dec ? char(Number(dec)) : ENTITY[name.toLowerCase()]!)) : s;

type Handler = { open: (name: string, attrs: string) => void; close: (name: string, text: string) => void };

/** Walks the tags. `close` gets the text directly inside the element that ends. */
function walk(xml: string, on: Handler) {
  const text: string[] = [""];
  let i = 0;
  const add = (s: string) => { text[text.length - 1] += s; };
  for (;;) {
    const lt = xml.indexOf("<", i);
    if (lt < 0) break;
    if (lt > i) add(decode(xml.slice(i, lt)));
    const skip = (start: string, end: string) => {
      if (!xml.startsWith(start, lt)) return false;
      const e = xml.indexOf(end, lt + start.length);
      if (e < 0) throw new WxrError("The file ends in the middle of a post. Export it again: the download was cut off.");
      if (start === "<![CDATA[") add(xml.slice(lt + 9, e));
      i = e + end.length;
      return true;
    };
    if (skip("<![CDATA[", "]]>") || skip("<!--", "-->") || skip("<?", "?>") || skip("<!", ">")) continue;
    const gt = xml.indexOf(">", lt);
    if (gt < 0) break;
    i = gt + 1;
    const raw = xml.slice(lt + 1, gt);
    if (raw[0] === "/") {
      on.close(raw.slice(1).trim(), text.length > 1 ? text.pop()! : "");
      continue;
    }
    const space = raw.search(/[\s/]/);
    const name = space < 0 ? raw : raw.slice(0, space);
    on.open(name, space < 0 ? "" : raw.slice(space));
    if (raw.endsWith("/")) on.close(name, "");
    else text.push("");
  }
}

const attr = (attrs: string, name: string) => decode(new RegExp(`\\s${name}="([^"]*)"`).exec(attrs)?.[1] ?? "");
/** "2019-05-04 10:20:00" (UTC) → ISO; WordPress writes zeros for "no date". */
function utc(value: string) {
  const m = /^(\d{4}-\d\d-\d\d) (\d\d:\d\d:\d\d)$/.exec(value.trim());
  if (!m || m[1]!.startsWith("0000")) return null;
  const d = new Date(`${m[1]}T${m[2]}Z`);
  return Number.isNaN(d.getTime()) ? null : d.toISOString();
}

export function readWxr(source: string): WpExport {
  // eslint-disable-next-line no-control-regex
  const xml = source.replace(/[\u0000-\u0008\u000b\u000c\u000e-\u001f]/g, "");
  if (!/<rss[\s>]/.test(xml.slice(0, 20_000)) || !xml.includes("<wp:wxr_version>")) throw new WxrError("This is not a WordPress export file. In WordPress, open Tools → Export, choose “All content” and download the file.");
  const out: WpExport = { title: "", url: "", authors: {}, categories: {}, items: [] };
  let item: (WpItem & { localDate: string }) | null = null;
  let term: WpTerm | null = null;
  let author = { login: "", name: "" };
  let cat = { id: 0, slug: "", name: "", parent: "" };
  let key = "";
  let channelLink = "";
  let ended = false;
  walk(xml, {
    open(name, attrs) {
      if (name === "item") item = { id: 0, type: "post", title: "", link: "", slug: "", status: "", date: null, modified: null, content: "", excerpt: "", author: "", password: false, parent: 0, fileUrl: "", terms: [], meta: {}, localDate: "" };
      else if (name === "category" && item) term = { domain: attr(attrs, "domain"), slug: safeDecode(attr(attrs, "nicename")), name: "" };
      else if (name === "wp:author") author = { login: "", name: "" };
      else if (name === "wp:category") cat = { id: 0, slug: "", name: "", parent: "" };
    },
    close(name, text) {
      if (name === "rss") ended = true;
      if (!item) {
        if (name === "title") out.title ||= text.trim();
        else if (name === "link") channelLink ||= text.trim();
        else if (name === "wp:base_blog_url") out.url = text.trim();
        else if (name === "wp:author_login") author.login = text;
        else if (name === "wp:author_display_name") author.name = text.trim();
        else if (name === "wp:author") out.authors[author.login] = author.name || author.login;
        else if (name === "wp:term_id") cat.id = Number(text);
        else if (name === "wp:category_nicename") cat.slug = safeDecode(text);
        else if (name === "wp:category_parent") cat.parent = safeDecode(text);
        else if (name === "wp:cat_name") cat.name = text.trim();
        else if (name === "wp:category" && cat.slug) out.categories[cat.slug] = { id: cat.id, name: plain(cat.name), parent: cat.parent };
        return;
      }
      switch (name) {
        case "item": {
          const { localDate, ...rest } = item;
          // Some exports have only the local time; close enough for an order and a day.
          if (!rest.date && rest.status !== "draft") rest.date = utc(localDate);
          out.items.push(rest);
          item = null;
          break;
        }
        case "category":
          if (term) item.terms.push({ ...term, name: plain(text) });
          term = null;
          break;
        case "title": item.title = text; break;
        case "link": item.link = text.trim(); break;
        case "dc:creator": item.author = text; break;
        case "content:encoded": item.content = text; break;
        case "excerpt:encoded": item.excerpt = text; break;
        case "wp:post_id": item.id = Number(text); break;
        case "wp:post_type": item.type = text.trim(); break;
        case "wp:post_name": item.slug = safeDecode(text.trim()); break;
        case "wp:status": item.status = text.trim(); break;
        case "wp:post_date": item.localDate = text; break;
        case "wp:post_date_gmt": item.date = utc(text); break;
        case "wp:post_modified_gmt": item.modified = utc(text); break;
        case "wp:post_password": item.password = text !== ""; break;
        case "wp:post_parent": item.parent = Number(text) || 0; break;
        case "wp:attachment_url": item.fileUrl = text.trim(); break;
        case "wp:meta_key": key = text; break;
        case "wp:meta_value": if (META.test(key)) item.meta[key] = text; break;
      }
    },
  });
  if (!ended) throw new WxrError("The file ends too early. Export it again: the download was cut off.");
  out.url = (out.url || channelLink).replace(/\/+$/, "");
  return out;
}

/** WordPress splits big exports into several files: read together they are one site. */
export function mergeExports(files: WpExport[]): WpExport {
  const [first, ...rest] = files;
  const hosts = new Set(files.map((f) => hostOf(f.url)));
  if (hosts.size > 1) throw new WxrError("These files come from different sites. Import one site at a time.");
  const items = new Map<number, WpItem>();
  for (const f of files) for (const it of f.items) items.set(it.id, it);
  return { ...first!, authors: Object.assign({}, first!.authors, ...rest.map((f) => f.authors)), categories: Object.assign({}, first!.categories, ...rest.map((f) => f.categories)), items: [...items.values()] };
}

/* ── Small helpers ─────────────────────────────────────────────────── */

export function safeDecode(s: string) {
  try {
    return decodeURIComponent(s);
  } catch {
    return s;
  }
}
const NAMED: Record<string, string> = { ...ENTITY, nbsp: " ", hellip: "…", ndash: "–", mdash: "—", lsquo: "‘", rsquo: "’", ldquo: "“", rdquo: "”", copy: "©", reg: "®", trade: "™", euro: "€", pound: "£", deg: "°", times: "×" };
/** Text of a title or name: tags out, entities decoded. */
export const plain = (html: string) =>
  html
    .replace(/<[^>]*>/g, "")
    .replace(/&(?:#x([0-9a-f]{1,6})|#(\d{1,7})|([a-z]+));/gi, (all, hex, dec, name) => (hex ? char(parseInt(hex, 16)) : dec ? char(Number(dec)) : (NAMED[name.toLowerCase()] ?? all)))
    .replace(/\s+/g, " ")
    .trim();

export const hostOf = (url: string) => {
  try {
    return new URL(url).host.toLowerCase().replace(/^www\./, "");
  } catch {
    return "";
  }
};
/** The key an address of the old site is known by: its path, or the post id of a "?p=12" address. */
export function linkKey(href: string, siteUrl: string): string | null {
  try {
    const u = new URL(href, `${siteUrl}/`);
    if (hostOf(u.href) !== hostOf(siteUrl)) return null;
    const id = u.searchParams.get("p") ?? u.searchParams.get("page_id");
    if (id && /^\d+$/.test(id)) return `?${id}`;
    return safeDecode(u.pathname).toLowerCase().replace(/\/+$/, "") || "/";
  } catch {
    return null;
  }
}

/* ── Planning ──────────────────────────────────────────────────────── */

/** What happens to a WordPress category: a category key of this site, "tag" or "drop". */
export type CategoryTarget = string;
export interface ImportOptions {
  /** Language of posts that carry none themselves. */
  lang: string;
  categories: Record<string, CategoryTarget>;
  fallbackCategory: string;
  allDrafts: boolean;
  pages: boolean;
  keepAuthors: boolean;
}
export interface WpImage { url: string; alt: string; caption: string }
/** One post, ready to send to /api/cms/import. */
export interface ImportPost {
  wpId: number;
  type: string;
  title: string;
  slug: string;
  lang: string;
  translationKey: string;
  status: "draft" | "scheduled" | "published";
  publishedAt: string | null;
  modifiedAt: string | null;
  content: string;
  excerpt: string;
  /** Empty = the site's own byline. */
  author: string;
  categories: string[];
  tags: string[];
  seoTitle: string;
  metaDescription: string;
  focusKeyword: string;
  noindex: boolean;
  canonicalUrl: string;
  featured: { url: string; alt: string } | null;
  /** Public address on the old site, empty when it never had one. */
  oldUrl: string;
  siteUrl: string;
  /** Hosts whose pictures belong to the old site. */
  imageHosts: string[];
  images: Record<string, WpImage>;
  gallery: number[];
  footnotes: string;
  /** Old address key → new address, only for links this post has. Empty = the page of a single picture, which has no place here. */
  links: Record<string, string>;
  notes: string[];
}

export const NOT_POSTS = new Set(["attachment", "nav_menu_item", "revision", "custom_css", "customize_changeset", "oembed_cache", "user_request", "wp_block", "wp_template", "wp_template_part", "wp_global_styles", "wp_navigation", "wp_font_family", "wp_font_face"]);
const SKIP_STATUS = new Set(["trash", "auto-draft", "inherit"]);

export const importable = (wp: WpExport, pages: boolean) => wp.items.filter((i) => (i.type === "post" || (pages && i.type === "page")) && !SKIP_STATUS.has(i.status) && (i.title.trim() || i.content.trim()));

/** First guess: a category of this site with the same slug or name; everything else stays as a tag. */
export function guessCategories(wp: WpExport): Record<string, CategoryTarget> {
  const same = (a: string, b: string) => slugify(a) === slugify(b);
  return Object.fromEntries(
    Object.entries(usedCategories(wp)).map(([slug, c]) => {
      const hit = CATEGORIES.find((x) => same(x.key, slug) || Object.values(x.text).some((t) => same(t.label, c.name)));
      return [slug, hit?.key ?? (/^(uncategori[sz]ed|bez-kategorii|allgemein|sin-categoria|non-classe)/.test(slug) ? "drop" : "tag")];
    }),
  );
}
/** Categories that posts really use, with how many. */
export function usedCategories(wp: WpExport) {
  const out: Record<string, { name: string; count: number }> = {};
  for (const i of wp.items) {
    if (i.type !== "post" || SKIP_STATUS.has(i.status)) continue;
    for (const t of i.terms) if (t.domain === "category") (out[t.slug] ??= { name: t.name, count: 0 }).count++;
  }
  return out;
}

/** Yoast "%%title%%" and Rank Math "%title%" patterns. A pattern with an unknown part is left out. */
function seoText(value: string | undefined, item: WpItem, site: string, excerpt: string) {
  if (!value) return "";
  const known: Record<string, string> = { title: plain(item.title), post_title: plain(item.title), sep: "|", separator_sa: "|", sitename: site, sitetitle: site, site_title: site, page: "", excerpt, post_excerpt: excerpt };
  const text = plain(value).replace(/%%([\w-]+)%%|%([a-z_]+)%/gi, (all, a, b) => known[String(a ?? b).toLowerCase()] ?? all);
  return /%%[\w-]+%%|%[a-z_]{3,}%/i.test(text) ? "" : text.replace(/\s+/g, " ").replace(/^[\s|]+|[\s|]+$/g, "");
}

export function planImport(wp: WpExport, opt: ImportOptions): ImportPost[] {
  const items = importable(wp, opt.pages);
  const files = new Map(wp.items.filter((i) => i.type === "attachment" && i.fileUrl).map((i) => [i.id, i]));
  const blocks = new Map(wp.items.filter((i) => i.type === "wp_block").map((i) => [i.id, i.content]));
  const image = (id: number): WpImage | null => {
    const f = files.get(id);
    return f ? { url: f.fileUrl, alt: plain(f.meta["_wp_attachment_image_alt"] ?? ""), caption: plain(f.excerpt) } : null;
  };
  const imageHosts = [...new Set([hostOf(wp.url), ...[...files.values()].map((f) => hostOf(f.fileUrl))])].filter(Boolean);
  const primary = (i: WpItem) => {
    const id = Number(i.meta["_yoast_wpseo_primary_category"] || i.meta["rank_math_primary_category"] || i.meta["_seopress_robots_primary_cat"]);
    return id ? Object.keys(wp.categories).find((slug) => wp.categories[slug]!.id === id) : undefined;
  };

  // Addresses first: links between posts need the new address of posts further down the file.
  const taken = new Set<string>();
  const place = new Map<number, { slug: string; lang: string; renamed: boolean }>();
  for (const i of items) {
    const code = i.terms.find((t) => t.domain === "language")?.slug.toLowerCase() ?? "";
    const lang = [code, code.split("-")[0]].find(isBlogLang) ?? opt.lang;
    const base = slugify(i.slug) || slugify(plain(i.title)) || `post-${i.id}`;
    let slug = base;
    for (let n = 2; taken.has(`${lang}/${slug}`); n++) slug = `${base.slice(0, 115)}-${n}`;
    taken.add(`${lang}/${slug}`);
    place.set(i.id, { slug, lang, renamed: slug !== base });
  }
  const links = new Map<string, string>();
  for (const i of items) {
    const p = place.get(i.id)!;
    const url = articleHref(p.slug, p.lang);
    const key = linkKey(i.link, wp.url);
    if (key && key !== "/") links.set(key, url);
    links.set(`?${i.id}`, url);
  }
  for (const f of files.values()) {
    const key = linkKey(f.link, wp.url);
    if (key && key !== "/" && !links.has(key)) links.set(key, "");
  }
  for (const c of categoryPaths(wp, opt)) links.set(c.path, c.url);

  return items.map((i) => {
    const { slug, lang, renamed } = place.get(i.id)!;
    const notes: string[] = [];
    if (renamed) notes.push(`Two items had the same address, so this one became “${slug}”.`);
    // Reusable blocks are separate items; put their text back where it was used.
    let content = i.content;
    for (let n = 0; n < 3 && /<!-- wp:block \{/.test(content); n++)
      content = content.replace(/<!-- wp:block (\{[^>]*?\}) \/-->/g, (all, json) => blocks.get(Number(/"ref":(\d+)/.exec(json)?.[1])) ?? all.replace("wp:block", "wp:missing-reusable-block"));

    const title = plain(i.title) || slug;
    if (title.length > 200) notes.push("The title was longer than 200 characters and was cut.");
    const excerpt = plain(i.excerpt);
    const m = i.meta;
    const text = (...keys: string[]) => keys.map((k) => seoText(m[k], i, wp.title, excerpt)).find(Boolean) ?? "";
    const seoTitle = text("_yoast_wpseo_title", "rank_math_title", "_aioseo_title", "_seopress_titles_title");
    const canonical = (m["_yoast_wpseo_canonical"] || m["rank_math_canonical_url"] || m["_seopress_robots_canonical"] || "").trim();
    // Pointing at the old address of the site itself would take the post out of search.
    const canonicalUrl = canonical && hostOf(canonical) && hostOf(canonical) !== hostOf(wp.url) ? canonical : "";

    let status: ImportPost["status"] = i.status === "publish" ? "published" : i.status === "future" ? "scheduled" : "draft";
    if (i.status === "private") notes.push("It was private in WordPress, so it came in as a draft.");
    if (i.status === "pending") notes.push("It was waiting for review, so it came in as a draft.");
    if (i.password && status !== "draft") {
      status = "draft";
      notes.push("It had a password in WordPress, so it came in as a draft.");
    }
    const wasPublic = i.status === "publish" && !i.password;
    if (opt.allDrafts) status = "draft";
    if (status === "scheduled" && !i.date) status = "draft";

    const cats = i.terms.filter((t) => t.domain === "category");
    const first = primary(i);
    if (first) cats.sort((a, b) => Number(b.slug === first) - Number(a.slug === first));
    const categories = [...new Set(cats.map((t) => opt.categories[t.slug] ?? "tag").filter((k) => k !== "tag" && k !== "drop"))];
    const tags = [...new Set([...i.terms.filter((t) => t.domain === "post_tag"), ...cats.filter((t) => (opt.categories[t.slug] ?? "tag") === "tag")].map((t) => t.name))];

    const images: Record<string, WpImage> = {};
    const ids = [...content.matchAll(/wp-image-(\d+)/g)].map((x) => Number(x[1]));
    for (const g of content.matchAll(/\[gallery[^\]]*?ids=["']?([\d,\s]+)/g)) ids.push(...g[1]!.split(",").map(Number));
    const gallery = /\[gallery(?![^\]]*ids=)/.test(content) ? [...files.values()].filter((f) => f.parent === i.id).map((f) => f.id) : [];
    for (const id of [...ids, ...gallery]) {
      const im = image(id);
      if (im) images[id] = im;
    }
    const own: Record<string, string> = {};
    for (const h of content.matchAll(/href=["']([^"']+)["']/g)) {
      const key = linkKey(plain(h[1]!), wp.url);
      const to = key ? links.get(key) : undefined;
      if (key && to !== undefined) own[key] = to;
    }
    const thumb = image(Number(m["_thumbnail_id"]));
    return {
      wpId: i.id,
      type: i.type,
      title,
      slug,
      lang,
      translationKey: BLOG_LANGS.length > 1 ? (i.terms.find((t) => t.domain === "post_translations")?.slug ?? "") : "",
      status,
      publishedAt: i.date,
      modifiedAt: i.modified,
      content,
      excerpt,
      author: opt.keepAuthors ? (wp.authors[i.author] ?? i.author) : "",
      categories: categories.length ? categories : [opt.fallbackCategory],
      tags,
      seoTitle: seoTitle === title ? "" : seoTitle,
      metaDescription: text("_yoast_wpseo_metadesc", "rank_math_description", "_aioseo_description", "_seopress_titles_desc"),
      focusKeyword: plain((m["_yoast_wpseo_focuskw"] || m["rank_math_focus_keyword"] || m["_seopress_analysis_target_kw"] || "").split(",")[0]!),
      noindex: m["_yoast_wpseo_meta-robots-noindex"] === "1" || /"noindex"/.test(m["rank_math_robots"] ?? "") || m["_seopress_robots_index"] === "yes",
      canonicalUrl,
      featured: thumb ? { url: thumb.url, alt: thumb.alt } : null,
      oldUrl: wasPublic ? i.link : "",
      siteUrl: wp.url,
      imageHosts,
      images,
      gallery,
      footnotes: m["footnotes"] ?? "",
      links: own,
      notes,
    };
  });
}

/** Old category pages that have a matching page here ("/category/news/local" → "/blog/category/news"). */
export function categoryPaths(wp: WpExport, opt: Pick<ImportOptions, "categories" | "lang">) {
  const base = linkKey(wp.url, wp.url)?.replace(/\/$/, "") ?? "";
  return Object.entries(opt.categories).flatMap(([slug, target]) => {
    if (target === "tag" || target === "drop") return [];
    const path = [slug];
    for (let p = wp.categories[slug]?.parent; p && path.length < 6 && !path.includes(p); p = wp.categories[p]?.parent) path.unshift(p);
    return [{ path: `${base}/category/${path.join("/")}`.toLowerCase(), url: categoryHref(target, opt.lang) }];
  });
}
