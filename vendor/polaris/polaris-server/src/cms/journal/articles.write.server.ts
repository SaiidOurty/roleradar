import { and, eq, ne } from "drizzle-orm";
import { getDb } from "@cms/db/client";
import { articles } from "@cms/db/schema";
import { pingIndexNow } from "@cms/studio/indexing.server";
import { pruneAutoBackups, saveBackup } from "@cms/studio/backup.server";
import { CATEGORY_KEYS, DEFAULT_AUTHOR, DEFAULT_CATEGORY, INTENTS, articleHref, asLang, isBlogLang, readingMinutes, slugify, type BlogLang, BLOG_LANGS, DEFAULT_LANG } from "./config";
import { urlOf } from "@cms/studio/site-adapter";
import { articleMoved } from "@cms/studio/redirects.server";
import { analyzeSeo } from "./seo";
import { rowToArticle, slugTaken } from "./articles.server";
import { isLive, type ArticleInput, type ArticleStatus } from "./types";

export class ArticleError extends Error {
  readonly status: number;
  constructor(message: string, status = 400) {
    super(message);
    this.status = status;
  }
}

export const MAX_CONTENT = 100_000;
const str = (v: unknown, max = MAX_CONTENT) => String(v ?? "").slice(0, max);
const strList = (v: unknown, max = 40, len = 200) =>
  (Array.isArray(v) ? v : typeof v === "string" ? v.split(/[\n,]/) : [])
    .map((x) => String(x).trim().slice(0, len))
    .filter(Boolean)
    .filter((x, i, a) => a.indexOf(x) === i)
    .slice(0, max);

/**
 * Blog pages render per request (no static cache), so there is nothing to revalidate. Kept as the
 * single hook so a future CDN purge has one place to go.
 */
export function revalidateJournal(_slugs: string[] = []) {}

function parseDate(v: unknown) {
  if (!v) return null;
  const d = new Date(String(v));
  if (Number.isNaN(d.getTime())) throw new ArticleError("publishedAt is not a valid date");
  return d;
}

/**
 * The translation key for a save. `translationOf` (an article id in the other language) wins: its key
 * is reused, or created from its slug and written back to it. Otherwise an explicit `translationKey`
 * ("" clears it), otherwise the stored one.
 */
async function resolveTranslationKey(p: ArticleInput, lang: BlogLang, id: number | null, stored: string) {
  const db = getDb();
  let key = stored;
  if (p.translationOf != null && p.translationOf !== "") {
    const otherId = Number(p.translationOf);
    if (!Number.isInteger(otherId) || otherId === id) throw new ArticleError("translationOf must be the id of another article");
    const [other] = await db.select({ id: articles.id, lang: articles.lang, slug: articles.slug, translationKey: articles.translationKey }).from(articles).where(eq(articles.id, otherId)).limit(1);
    if (!other) throw new ArticleError("translationOf: article not found", 404);
    if (asLang(other.lang) === lang) throw new ArticleError("translationOf must point at an article in another language");
    key = other.translationKey || slugify(other.slug);
    if (!other.translationKey) await db.update(articles).set({ translationKey: key }).where(eq(articles.id, other.id));
  } else if (p.translationKey !== undefined) {
    key = slugify(str(p.translationKey, 120));
  }
  if (key) {
    const clash = await db
      .select({ id: articles.id })
      .from(articles)
      .where(and(eq(articles.translationKey, key), eq(articles.lang, lang), id != null ? ne(articles.id, id) : undefined))
      .limit(1);
    if (clash.length) throw new ArticleError(`Another ${lang.toUpperCase()} article already uses translation key "${key}".`, 409);
  }
  return key;
}

/**
 * Create or update an article (POST /api/cms/posts {action:"save"} and the Studio editor).
 * Polaris semantics: `save` takes the full article; pass `id` to update; slug derives from the title
 * when missing. Every update snapshots the previous row first. `ping: false` keeps search engines out of it
 * (an import of hundreds of old posts is not news).
 */
export async function saveArticle(p: ArticleInput, opts: { ping?: boolean } = {}) {
  const db = getDb();
  const id = p.id != null && p.id !== "" ? Number(p.id) : null;
  if (id != null && !Number.isInteger(id)) throw new ArticleError("Invalid id");

  const before = id != null ? (await db.select().from(articles).where(eq(articles.id, id)).limit(1))[0] : undefined;
  if (id != null && !before) throw new ArticleError("Article not found", 404);

  if (p.lang != null && p.lang !== "" && !isBlogLang(p.lang)) throw new ArticleError(`lang must be one of: ${BLOG_LANGS.join(", ")}`);
  const lang: BlogLang = isBlogLang(p.lang) ? p.lang : before ? asLang(before.lang) : DEFAULT_LANG;
  const author = DEFAULT_AUTHOR[lang];

  const title = str(p.title, 200).trim();
  if (!title) throw new ArticleError("Title is required");
  const slug = slugify(str(p.slug, 200) || title);
  if (!slug) throw new ArticleError("Slug is required");
  if (await slugTaken(slug, lang, id ?? undefined)) throw new ArticleError(`An ${lang.toUpperCase()} article with that slug already exists.`, 409);

  const content = str(p.content);
  const excerpt = str(p.excerpt, 600).trim();
  const metaDescription = str(p.metaDescription || excerpt, 400).trim();
  const focusKeyword = str(p.focusKeyword, 120).trim();
  const requested = (p.status ?? "draft") as ArticleStatus;
  const status: ArticleStatus = ["draft", "scheduled", "published"].includes(requested) ? requested : "draft";

  const cats = strList(p.categories?.length ? p.categories : [p.category ?? DEFAULT_CATEGORY], 6, 40).filter((c) => (CATEGORY_KEYS as string[]).includes(c));
  const categories = cats.length ? cats : [DEFAULT_CATEGORY];

  const pillarId = p.isPillar ? null : p.pillarId != null && p.pillarId !== "" ? Number(p.pillarId) : null;
  if (pillarId != null && (!Number.isInteger(pillarId) || pillarId === id)) throw new ArticleError("Invalid pillar");

  const translationKey = await resolveTranslationKey(p, lang, id, before?.translationKey ?? "");

  let publishedAt = parseDate(p.publishedAt) ?? before?.publishedAt ?? null;
  if (status === "scheduled") {
    if (!p.publishedAt) throw new ArticleError("Pick a publish date to schedule");
    publishedAt = parseDate(p.publishedAt);
  } else if (status === "published" && !publishedAt) {
    publishedAt = new Date();
  }
  // Scheduling in the past is just publishing.
  const finalStatus: ArticleStatus = status === "scheduled" && publishedAt! <= new Date() ? "published" : status;

  const seoTitle = p.seoTitle === undefined ? (before?.seoTitle ?? "") : str(p.seoTitle, 200).trim();
  const canonicalUrl = p.canonicalUrl === undefined ? (before?.canonicalUrl ?? "") : str(p.canonicalUrl, 500).trim();
  if (canonicalUrl && !/^https?:\/\/[^\s"<>]+$/i.test(canonicalUrl)) throw new ArticleError("canonicalUrl must be a full address starting with https://");

  const row = {
    lang,
    slug,
    translationKey,
    title,
    seoTitle,
    canonicalUrl,
    noindex: p.noindex === undefined ? (before?.noindex ?? false) : p.noindex === true,
    excerpt,
    metaDescription,
    focusKeyword,
    category: categories[0]!,
    categories,
    tags: strList(p.tags, 20, 60),
    authorName: str(p.authorName, 120).trim() || author.name,
    authorBio: str(p.authorBio ?? (before ? before.authorBio : author.bio), 600).trim(),
    content,
    featuredImage: str(p.featuredImage, 1000).trim(),
    featuredImageAlt: str(p.featuredImageAlt, 300).trim(),
    summary: strList(p.summary, 8, 300),
    readingTime: readingMinutes(content),
    status: finalStatus,
    intent: (INTENTS as readonly string[]).includes(String(p.intent)) ? String(p.intent) : "informational",
    isPillar: p.isPillar === true,
    isHighlighted: p.isHighlighted === true,
    pillarId,
    seoScore: analyzeSeo({ title: seoTitle || title, metaDescription, slug, focusKeyword, content }).score,
    publishedAt,
    updatedAt: new Date(),
  };

  let saved;
  if (before) {
    await saveBackup("auto", before.slug, before);
    void pruneAutoBackups();
    [saved] = await db.update(articles).set(row).where(eq(articles.id, before.id)).returning();
  } else {
    [saved] = await db.insert(articles).values(row).returning();
    await saveBackup("auto", saved!.slug, saved);
  }
  if (!saved) throw new ArticleError("Save failed", 500);

  const article = rowToArticle(saved);
  // A public address changed: keep its links and rankings with a permanent redirect.
  const moved = before && urlOf(rowToArticle(before)) !== urlOf(article);
  if (moved && isLive(rowToArticle(before))) {
    await articleMoved(urlOf(rowToArticle(before)), urlOf(article)).catch(() => console.error("[polaris] Could not add the redirect for a changed slug"));
  }
  revalidateJournal(before && before.slug !== slug ? [slug, before.slug] : [slug]);
  if (finalStatus === "published" && opts.ping !== false) pingIndexNow([articleHref(slug, lang)]);
  return article;
}

export async function setArticleStatus(id: number, status: ArticleStatus, publishedAt?: string | null) {
  const db = getDb();
  const [before] = await db.select().from(articles).where(eq(articles.id, id)).limit(1);
  if (!before) throw new ArticleError("Article not found", 404);
  const patch: Partial<typeof articles.$inferInsert> = { status, updatedAt: new Date() };
  if (status === "published" && !before.publishedAt) patch.publishedAt = new Date();
  if (status === "scheduled") {
    const d = parseDate(publishedAt);
    if (!d) throw new ArticleError("Pick a publish date to schedule");
    patch.publishedAt = d;
  }
  await saveBackup("auto", before.slug, before);
  await db.update(articles).set(patch).where(eq(articles.id, id));
  revalidateJournal([before.slug]);
  if (status === "published") pingIndexNow([articleHref(before.slug, asLang(before.lang))]);
}

export async function deleteArticle(id: number) {
  const db = getDb();
  const [before] = await db.select().from(articles).where(eq(articles.id, id)).limit(1);
  if (!before) throw new ArticleError("Article not found", 404);
  await saveBackup("pre-delete", before.slug, before);
  // Clusters pointing at a deleted pillar fall back to automatic clustering.
  await db.update(articles).set({ pillarId: null }).where(eq(articles.pillarId, id));
  await db.delete(articles).where(eq(articles.id, id));
  revalidateJournal([before.slug]);
}

/** Recompute stored SEO scores (Polaris "recompute-scores"). */
export async function recomputeScores() {
  const db = getDb();
  const rows = await db.select().from(articles);
  for (const r of rows) {
    const score = analyzeSeo({ title: r.seoTitle || r.title, metaDescription: r.metaDescription || r.excerpt, slug: r.slug, focusKeyword: r.focusKeyword, content: r.content }).score;
    if (score !== r.seoScore) await db.update(articles).set({ seoScore: score }).where(eq(articles.id, r.id));
  }
  return rows.length;
}
