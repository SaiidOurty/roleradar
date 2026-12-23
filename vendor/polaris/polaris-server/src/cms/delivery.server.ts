// The read API's answers: published content only, ready to show. Every site framework gets the same finished pieces
// (addresses, HTML, search data), so none of these rules has to be written again in another language.
import { getAdjacent, getLiveArticleBySlug, getLiveSummaries, getRelatedArticles } from "./journal/articles.server";
import { BLOG_LANGS, CATEGORIES, DEFAULT_LANG, MIN_LISTING_POSTS, TOC_MIN_HEADINGS, articleHref, categoryHref, categoryLabel, categoryText, journalPath, labels, langLocale, langName, rssHref, type BlogLang } from "./journal/config";
import { mediaSet, withMediaSets } from "./journal/images";
import { renderMarkdown } from "./journal/markdown";
import { PAGE_SIZE, absoluteUrl, paginate } from "./journal/public.server";
import { displayDate, formatLongDate, updatedAfterPublish } from "./components/journal/format";
import { settings } from "./settings";
import { site } from "./site";
import { getMediaSizes } from "./studio/media.server";
import { markdownOf } from "./studio/site-adapter";
import type { ArticleSummary } from "./journal/types";

const abs = (path: string) => absoluteUrl(path, site.url);
interface Alternate {
  lang: string;
  url: string;
}
/** hreflang links; only when a page exists in two or more languages. */
function alternates(pages: { lang: BlogLang; path: string }[]): Alternate[] {
  if (pages.length < 2) return [];
  const main = pages.find((p) => p.lang === DEFAULT_LANG) ?? pages[0]!;
  return [...pages.map((p) => ({ lang: p.lang, url: abs(p.path) })), { lang: "x-default", url: abs(main.path) }];
}

export function siteInfo() {
  return {
    name: site.name,
    url: site.url,
    trailingSlash: settings.site.trailingSlash,
    languages: BLOG_LANGS.map((l, i) => ({
      code: l,
      name: langName(l),
      locale: langLocale(l),
      blogPath: settings.languages[i]!.blogPath,
      categoryPath: settings.languages[i]!.categoryPath,
      blogUrl: journalPath(l),
      rssUrl: rssHref(l),
      labels: labels(l),
      categories: CATEGORIES.map((c) => ({ key: c.key, label: categoryLabel(c.key, l), blurb: categoryText(c.key, l)?.blurb ?? "", url: categoryHref(c.key, l) })),
    })),
  };
}

function card(a: ArticleSummary) {
  const date = displayDate(a);
  return {
    id: a.id,
    lang: a.lang,
    slug: a.slug,
    url: articleHref(a.slug, a.lang),
    title: a.title,
    excerpt: a.excerpt || a.metaDescription,
    category: { key: a.category, label: categoryLabel(a.category, a.lang), url: categoryHref(a.category, a.lang) },
    tags: a.tags,
    author: a.authorName,
    image: a.featuredImage,
    imageAlt: a.featuredImageAlt,
    imageSet: mediaSet(a.featuredImage) ?? "",
    readingMinutes: a.readingTime,
    isHighlighted: a.isHighlighted,
    publishedAt: date,
    updatedAt: a.updatedAt,
    dateText: formatLongDate(date, a.lang),
    updatedText: updatedAfterPublish(a) ? formatLongDate(a.updatedAt, a.lang) : "",
  };
}

export async function listing(lang: BlogLang, opts: { category?: string | undefined; tag?: string | undefined; page: number; pageSize?: number | undefined }) {
  const everywhere = await getLiveSummaries("all");
  const all = everywhere.filter((a) => a.lang === lang);
  const tag = opts.tag?.toLowerCase();
  const match = (a: ArticleSummary) => (!opts.category || a.categories.includes(opts.category)) && (!tag || a.tags.some((t) => t.toLowerCase() === tag));
  const p = paginate(all.filter(match), opts.page, Math.min(100, Math.max(1, opts.pageSize ?? PAGE_SIZE)));
  const base = (l: BlogLang) => (opts.category ? categoryHref(opts.category, l) : journalPath(l));
  const at = (n: number) => (n > 1 ? `${base(lang)}?page=${n}` : base(lang));
  const text = opts.category ? categoryText(opts.category, lang) : undefined;
  const indexable = p.total >= MIN_LISTING_POSTS && !tag;
  const inOthers = BLOG_LANGS.filter((l) => everywhere.filter((a) => a.lang === l && match(a)).length >= MIN_LISTING_POSTS);
  const title = text?.seoTitle || text?.label || labels(lang).blog;
  return {
    items: p.items.map(card),
    page: p.page,
    totalPages: p.totalPages,
    total: p.total,
    newerUrl: p.page > 1 ? at(p.page - 1) : "",
    olderUrl: p.page < p.totalPages ? at(p.page + 1) : "",
    heading: text?.label ?? labels(lang).blog,
    blurb: text?.blurb ?? "",
    categories: CATEGORIES.map((c) => ({ key: c.key, label: categoryLabel(c.key, lang), url: categoryHref(c.key, lang), count: all.filter((a) => a.categories.includes(c.key)).length })).filter((c) => c.count),
    seo: {
      title: `${title}${p.page > 1 ? ` (${p.page})` : ""} | ${site.name}`,
      description: text?.seoDescription || text?.blurb || "",
      canonical: abs(at(p.page)),
      robots: indexable ? "index, follow, max-image-preview:large" : "noindex, follow",
      image: settings.site.shareImage ? abs(settings.site.shareImage) : "",
      imageAlt: "",
      type: "website",
      alternates: indexable && p.page === 1 ? alternates(inOthers.map((l) => ({ lang: l, path: base(l) }))) : [],
      jsonLd: "",
    },
  };
}

export async function post(lang: BlogLang, slug: string) {
  const a = await getLiveArticleBySlug(slug, lang);
  if (!a) return null;
  const [all, adjacent, related, sizes] = await Promise.all([a.translationKey ? getLiveSummaries("all") : [], getAdjacent(a), getRelatedArticles(a, 3), getMediaSizes(`${a.content}\n${a.featuredImage}`)]);
  const { html, headings } = renderMarkdown(a.content, { lang, sizes, base: articleHref(a.slug, lang) });
  const versions = all.filter((x) => x.translationKey === a.translationKey);
  const url = abs(articleHref(a.slug, lang));
  const canonical = a.canonicalUrl || url;
  const image = a.featuredImage || settings.site.shareImage;
  const featured = sizes[a.featuredImage.match(/\/media\/([0-9a-f-]{36})\//i)?.[1]?.toLowerCase() ?? ""];
  const summary = card(a);
  const org = { "@type": "Organization", name: site.name, url: site.url, ...(settings.site.logo ? { logo: { "@type": "ImageObject", url: abs(settings.site.logo) } } : {}) };
  const jsonLd = {
    "@context": "https://schema.org",
    "@graph": [
      {
        "@type": "BlogPosting",
        headline: a.title,
        description: a.metaDescription,
        ...(image ? { image: [abs(image)] } : {}),
        datePublished: summary.publishedAt,
        dateModified: a.updatedAt,
        inLanguage: lang,
        mainEntityOfPage: url,
        // The site itself is an organisation; any other byline is a person.
        author: a.authorName === site.name ? org : { "@type": "Person", name: a.authorName },
        publisher: org,
      },
      {
        "@type": "BreadcrumbList",
        itemListElement: [
          { "@type": "ListItem", position: 1, name: labels(lang).blog, item: abs(journalPath(lang)) },
          { "@type": "ListItem", position: 2, name: summary.category.label, item: abs(summary.category.url) },
          { "@type": "ListItem", position: 3, name: a.title, item: url },
        ],
      },
    ],
  };
  return {
    ...summary,
    imageWidth: featured?.width ?? null,
    imageHeight: featured?.height ?? null,
    authorBio: a.authorBio,
    summary: a.summary,
    html: withMediaSets(html, "(min-width: 820px) 760px, 92vw"),
    headings,
    showContents: headings.length >= TOC_MIN_HEADINGS,
    markdownUrl: markdownOf(a) ?? "",
    translations: versions.filter((v) => v.id !== a.id).map((v) => ({ lang: v.lang, languageName: langName(v.lang), title: v.title, url: articleHref(v.slug, v.lang) })),
    related: related.map(card),
    older: adjacent.prev ? card(adjacent.prev) : null,
    newer: adjacent.next ? card(adjacent.next) : null,
    seo: {
      title: a.seoTitle || a.title,
      description: a.metaDescription,
      canonical,
      robots: a.noindex ? "noindex, follow" : "index, follow, max-image-preview:large",
      image: image ? abs(image) : "",
      imageAlt: a.featuredImageAlt || a.title,
      type: "article",
      // A page that is hidden or points elsewhere must not announce translations.
      alternates: a.noindex || a.canonicalUrl ? [] : alternates(versions.filter((v) => !v.noindex && !v.canonicalUrl).map((v) => ({ lang: v.lang, path: articleHref(v.slug, v.lang) }))),
      // "<" is escaped so that no text can close the script element.
      jsonLd: JSON.stringify(jsonLd).replace(/</g, "\\u003c"),
    },
  };
}

const xml = (s: string) => s.replace(/[<>&'"]/g, (c) => ({ "<": "&lt;", ">": "&gt;", "&": "&amp;", "'": "&apos;", '"': "&quot;" })[c]!);

/** sitemap.xml: the pages from polaris.config.json, the listings with enough posts, and every indexable post. */
export async function sitemapXml() {
  const posts = await getLiveSummaries("all");
  const entry = (path: string, lastmod: string, alts: Alternate[] = []) =>
    `  <url>\n    <loc>${xml(abs(path))}</loc>\n${alts.map((a) => `    <xhtml:link rel="alternate" hreflang="${a.lang}" href="${xml(a.url)}"/>\n`).join("")}${lastmod ? `    <lastmod>${lastmod.slice(0, 10)}</lastmod>\n` : ""}  </url>`;
  const newest = (list: ArticleSummary[]) => list.reduce((m, p) => (p.updatedAt > m ? p.updatedAt : m), "");
  const listingEntries = (path: (l: BlogLang) => string, inIt: (p: ArticleSummary) => boolean) => {
    const live = BLOG_LANGS.map((l) => ({ lang: l, path: path(l), posts: posts.filter((p) => p.lang === l && inIt(p)) })).filter((x) => x.posts.length >= MIN_LISTING_POSTS);
    return live.map((x) => entry(x.path, newest(x.posts), alternates(live)));
  };
  const open = posts.filter((p) => !p.noindex && !p.canonicalUrl);
  const urls = [
    ...settings.pages.map((p) => entry(p.url, "")),
    ...listingEntries(journalPath, () => true),
    ...CATEGORIES.flatMap((c) => listingEntries((l) => categoryHref(c.key, l), (p) => p.categories.includes(c.key))),
    ...open.map((p) => entry(articleHref(p.slug, p.lang), p.updatedAt, p.translationKey ? alternates(open.filter((o) => o.translationKey === p.translationKey).map((o) => ({ lang: o.lang, path: articleHref(o.slug, o.lang) }))) : [])),
  ];
  return `<?xml version="1.0" encoding="UTF-8"?>\n<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9" xmlns:xhtml="http://www.w3.org/1999/xhtml">\n${urls.join("\n")}\n</urlset>\n`;
}

/** RSS 2.0: the 30 newest posts of a language. */
export async function rssXml(lang: BlogLang) {
  const items = (await getLiveSummaries(lang)).filter((a) => !a.noindex).slice(0, 30);
  const date = (a: ArticleSummary) => new Date(displayDate(a)).toUTCString();
  const rows = items.map((a) => {
    const link = xml(abs(articleHref(a.slug, lang)));
    const topics = [categoryLabel(a.category, lang), ...a.tags].map((c) => `<category>${xml(c)}</category>`).join("");
    return `<item>\n<title>${xml(a.title)}</title>\n<link>${link}</link>\n<guid isPermaLink="true">${link}</guid>\n<pubDate>${date(a)}</pubDate>\n<dc:creator>${xml(a.authorName)}</dc:creator>\n${topics}\n<description>${xml(a.metaDescription || a.excerpt)}</description>\n</item>`;
  });
  return `<?xml version="1.0" encoding="UTF-8"?>\n<rss version="2.0" xmlns:atom="http://www.w3.org/2005/Atom" xmlns:dc="http://purl.org/dc/elements/1.1/">\n<channel>\n<title>${xml(`${site.name}: ${labels(lang).blog}`)}</title>\n<link>${xml(abs(journalPath(lang)))}</link>\n<atom:link href="${xml(abs(rssHref(lang)))}" rel="self" type="application/rss+xml"/>\n<description>${xml(`${labels(lang).blog}, ${site.name}`)}</description>\n<language>${langLocale(lang).toLowerCase()}</language>\n${items[0] ? `<lastBuildDate>${date(items[0])}</lastBuildDate>\n` : ""}${rows.join("\n")}\n</channel>\n</rss>\n`;
}

/** llms.txt: a plain list of the site's pages and posts for AI assistants. */
export async function llmsTxt() {
  const posts = (await getLiveSummaries("all")).filter((p) => !p.noindex);
  const line = (title: string, path: string, about = "") => `- [${title.replace(/[[\]]/g, "")}](${abs(path)})${about ? `: ${about.replace(/\s+/g, " ").trim()}` : ""}`;
  const parts = BLOG_LANGS.flatMap((l) => {
    const own = posts.filter((p) => p.lang === l);
    return own.length ? ["", `## ${labels(l).blog}${BLOG_LANGS.length > 1 ? ` (${langName(l)})` : ""}`, "", ...own.map((p) => line(p.title, markdownOf(p) ?? articleHref(p.slug, l), p.metaDescription || p.excerpt))] : [];
  });
  return [`# ${site.name}`, ...(settings.pages.length ? ["", "## Pages", "", ...settings.pages.map((p) => line(p.title, p.url))] : []), ...parts, ""].join("\n");
}
