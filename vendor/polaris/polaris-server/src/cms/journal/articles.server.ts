import { and, desc, eq, lte, ne, or, sql, type SQL } from "drizzle-orm";
import { getDb } from "@cms/db/client";
import { articles } from "@cms/db/schema";
import { CATEGORY_KEYS, DEFAULT_CATEGORY, INTENTS, DEFAULT_LANG, asLang, type BlogLang, type Intent } from "./config";
import type { Article, ArticleSummary } from "./types";

type Row = typeof articles.$inferSelect;

/** A language, or "all" for tools that look across both blogs (Studio, sitemap, the agent API). */
export type LangFilter = BlogLang | "all";
const inLang = (lang: LangFilter) => (lang === "all" ? undefined : eq(articles.lang, lang));

const strings = (v: unknown) => (Array.isArray(v) ? v.filter((x): x is string => typeof x === "string") : []);

export function rowToArticle(r: Row): Article {
  const cats = strings(r.categories).filter((c) => (CATEGORY_KEYS as string[]).includes(c));
  const categories = cats.length ? cats : [CATEGORY_KEYS.includes(r.category as never) ? r.category : DEFAULT_CATEGORY];
  return {
    id: r.id,
    lang: asLang(r.lang),
    slug: r.slug,
    translationKey: r.translationKey,
    title: r.title,
    excerpt: r.excerpt,
    metaDescription: r.metaDescription || r.excerpt,
    focusKeyword: r.focusKeyword,
    seoTitle: r.seoTitle,
    canonicalUrl: r.canonicalUrl,
    noindex: r.noindex,
    category: categories[0]!,
    categories,
    tags: strings(r.tags),
    authorName: r.authorName,
    authorBio: r.authorBio,
    content: r.content,
    featuredImage: r.featuredImage,
    featuredImageAlt: r.featuredImageAlt,
    summary: strings(r.summary),
    readingTime: r.readingTime,
    status: r.status,
    intent: (INTENTS as readonly string[]).includes(r.intent) ? (r.intent as Intent) : "informational",
    isPillar: r.isPillar,
    isHighlighted: r.isHighlighted,
    pillarId: r.pillarId,
    seoScore: r.seoScore,
    publishedAt: r.publishedAt?.toISOString() ?? null,
    createdAt: r.createdAt.toISOString(),
    updatedAt: r.updatedAt.toISOString(),
  };
}

export function toSummary(a: Article): ArticleSummary {
  const { content: _c, authorBio: _b, ...rest } = a;
  void _c;
  void _b;
  return rest;
}

/** Public visibility: published, or scheduled and due. Scheduled posts go live on their own. */
export const liveWhere = (): SQL =>
  or(eq(articles.status, "published"), and(eq(articles.status, "scheduled"), lte(articles.publishedAt, sql`now()`)))!;

const liveOrder = [desc(articles.publishedAt), desc(articles.id)];

/* ── Public ─────────────────────────────────────────────────────────── */

export async function getLiveArticles(lang: LangFilter = DEFAULT_LANG): Promise<Article[]> {
  const rows = await getDb().select().from(articles).where(and(liveWhere(), inLang(lang))).orderBy(...liveOrder);
  return rows.map(rowToArticle);
}

export async function getLiveSummaries(lang: LangFilter = DEFAULT_LANG): Promise<ArticleSummary[]> {
  return (await getLiveArticles(lang)).map(toSummary);
}

export async function getLiveArticleBySlug(slug: string, lang: BlogLang) {
  const [row] = await getDb().select().from(articles).where(and(eq(articles.slug, slug), eq(articles.lang, lang), liveWhere())).limit(1);
  return row ? rowToArticle(row) : null;
}

/** The live post in the other language with the same translation key, if any. */
export async function getLiveTranslation(a: Pick<Article, "id" | "lang" | "translationKey">) {
  if (!a.translationKey) return null;
  const [row] = await getDb()
    .select({ slug: articles.slug, lang: articles.lang, title: articles.title })
    .from(articles)
    .where(and(eq(articles.translationKey, a.translationKey), ne(articles.lang, a.lang), ne(articles.id, a.id), liveWhere()))
    .limit(1);
  return row ? { slug: row.slug, lang: asLang(row.lang), title: row.title } : null;
}

/** Same primary-or-secondary category, newest first; topped up with the latest if the category is thin. */
export async function getRelatedArticles(a: Pick<Article, "id" | "category" | "lang">, limit = 3) {
  const all = await getLiveArticles(a.lang);
  const others = all.filter((x) => x.id !== a.id);
  const same = others.filter((x) => x.categories.includes(a.category));
  const rest = others.filter((x) => !x.categories.includes(a.category));
  return [...same, ...rest].slice(0, limit).map(toSummary);
}

/** Chronological neighbours in the same language: `prev` is older, `next` is newer. */
export async function getAdjacent(a: Pick<Article, "id" | "lang">) {
  const all = await getLiveSummaries(a.lang); // newest first
  const i = all.findIndex((x) => x.id === a.id);
  if (i < 0) return { prev: null, next: null };
  return { prev: all[i + 1] ?? null, next: all[i - 1] ?? null };
}

/* ── Admin (Studio) ─────────────────────────────────────────────────── */

export async function getAllArticlesAdmin(): Promise<Article[]> {
  const rows = await getDb().select().from(articles).orderBy(desc(articles.updatedAt));
  return rows.map(rowToArticle);
}

export async function getArticleByIdAdmin(id: number) {
  if (!Number.isInteger(id)) return null;
  const [row] = await getDb().select().from(articles).where(eq(articles.id, id)).limit(1);
  return row ? rowToArticle(row) : null;
}

export async function slugTaken(slug: string, lang: BlogLang, exceptId?: number) {
  const same = and(eq(articles.slug, slug), eq(articles.lang, lang));
  const [row] = await getDb()
    .select({ id: articles.id })
    .from(articles)
    .where(exceptId ? and(same, ne(articles.id, exceptId)) : same)
    .limit(1);
  return !!row;
}
