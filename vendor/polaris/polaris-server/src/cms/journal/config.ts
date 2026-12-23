/**
 * Blog + admin configuration (client-safe: no secrets, no DB). Languages, categories, addresses and the default
 * byline come from polaris.config.json through ../settings.
 */
import { labelsFor } from "../labels";
import { settings, type CategoryText } from "../settings";

/** A language code from polaris.config.json. */
export type BlogLang = string;
export const BLOG_LANGS: BlogLang[] = settings.languages.map((l) => l.code);
export const DEFAULT_LANG: BlogLang = BLOG_LANGS[0]!;
export const isBlogLang = (v: unknown): v is BlogLang => typeof v === "string" && BLOG_LANGS.includes(v);
export const asLang = (v: unknown): BlogLang => (isBlogLang(v) ? v : DEFAULT_LANG);
const langOf = (code: BlogLang) => settings.languages.find((l) => l.code === code) ?? settings.languages[0]!;
export const langName = (code: BlogLang) => langOf(code).name;
export const labels = (code: BlogLang) => labelsFor(code, langOf(code).labels);
export const langLocale = (code: BlogLang) => langOf(code).locale;

export const STUDIO_PATH = "/studio";

export const CATEGORIES = settings.categories;

/** Blog index and category pages listing fewer articles than this are noindex and stay out of the
 *  sitemap: a listing of one or two cards is thin. They become indexable as articles go live. */
export const MIN_LISTING_POSTS = 3;

/** Posts with at least this many H2/H3 headings get a table of contents. */
export const TOC_MIN_HEADINGS = 3;

export type CategoryKey = string;
export const CATEGORY_KEYS: CategoryKey[] = CATEGORIES.map((c) => c.key);
/** For posts saved without a category: the last one in the config. */
export const DEFAULT_CATEGORY: CategoryKey = CATEGORY_KEYS.at(-1)!;
export const isCategory = (key: string): key is CategoryKey => CATEGORY_KEYS.includes(key);
export const categoryText = (key: string, lang: BlogLang = DEFAULT_LANG): CategoryText | undefined => {
  const text = CATEGORIES.find((c) => c.key === key)?.text;
  return text?.[lang] ?? text?.[DEFAULT_LANG];
};
export const categoryLabel = (key: string, lang: BlogLang = DEFAULT_LANG) => categoryText(key, lang)?.label ?? key;

export const INTENTS = ["informational", "commercial", "transactional", "navigational"] as const;
export type Intent = (typeof INTENTS)[number];
export const INTENT_LABELS: Record<Intent, string> = {
  informational: "Informational: answers a question or teaches",
  commercial: "Commercial: compares or evaluates options",
  transactional: "Transactional: a purchase or action",
  navigational: "Navigational: a brand or a specific page",
};
export const INTENT_SHORT: Record<Intent, string> = {
  informational: "Info",
  commercial: "Commercial",
  transactional: "Transactional",
  navigational: "Navigational",
};

/** Byline of posts saved without an author, per language. */
export const DEFAULT_AUTHOR: Record<BlogLang, { name: string; bio: string }> = settings.author;

const slash = settings.site.trailingSlash ? "/" : "";
/** Blog index of a language. */
export const journalPath = (lang: BlogLang = DEFAULT_LANG) => `${langOf(lang).blogPath}${slash}`;
export const articleHref = (slug: string, lang: BlogLang = DEFAULT_LANG) => `${langOf(lang).blogPath}/${slug}${slash}`;
export const categoryHref = (key: string, lang: BlogLang = DEFAULT_LANG) => `${langOf(lang).categoryPath}/${key}${slash}`;
export const rssHref = (lang: BlogLang = DEFAULT_LANG) => `${langOf(lang).blogPath}/rss.xml`;

/**
 * Transliterating slugify (Polaris's deleted non-ASCII letters: "Łódź" → "d").
 * "Café Granny Squares" → "cafe-granny-squares", "Żółta łódź" → "zolta-lodz".
 */
export function slugify(input: string) {
  return input
    .normalize("NFKD")
    .replace(/[̀-ͯ]/g, "")
    .replace(/ł/g, "l")
    .replace(/Ł/g, "L")
    .replace(/ø/g, "o")
    .replace(/æ/g, "ae")
    .replace(/œ/g, "oe")
    .replace(/ß/g, "ss")
    .replace(/&/g, " and ")
    .toLowerCase()
    .replace(/[^a-z0-9\s-]/g, " ")
    .trim()
    .replace(/[\s-]+/g, "-")
    .replace(/^-+/, "")
    .slice(0, 120)
    .replace(/-+$/, "");
}

/** Words of prose: fenced code and chart blocks don't count toward length or reading time. */
export const wordCount = (md: string) => md.replace(/^```[\s\S]*?^```/gm, " ").trim().split(/\s+/).filter(Boolean).length;
export const readingMinutes = (md: string) => Math.max(1, Math.round(wordCount(md) / 200));
