// Blog and admin tables (Postgres).
import { sql } from "drizzle-orm";
import { customType, boolean, index, integer, jsonb, pgEnum, pgTable, serial, smallint, text, timestamp, uniqueIndex, uuid, varchar } from "drizzle-orm/pg-core";

export const ARTICLE_STATUSES = ["draft", "scheduled", "published"] as const;
export const articleStatus = pgEnum("article_status", ARTICLE_STATUSES);

const bytea = customType<{ data: Buffer; driverData: Buffer }>({ dataType: () => "bytea" });

export const articles = pgTable(
  "articles",
  {
    id: serial("id").primaryKey(),
    /** A language code from polaris.config.json. */
    lang: varchar("lang", { length: 10 }).notNull().default("en"),
    slug: varchar("slug", { length: 200 }).notNull(),
    /** Shared by a post and its translation (one per language). Empty = no translation. */
    translationKey: varchar("translation_key", { length: 120 }).notNull().default(""),
    title: varchar("title", { length: 200 }).notNull(),
    excerpt: text("excerpt").notNull().default(""),
    metaDescription: text("meta_description").notNull().default(""),
    focusKeyword: varchar("focus_keyword", { length: 120 }).notNull().default(""),
    /** Title for search results and sharing; empty = the article title. */
    seoTitle: varchar("seo_title", { length: 200 }).notNull().default(""),
    /** Set only when another page is the original of this text. */
    canonicalUrl: varchar("canonical_url", { length: 500 }).notNull().default(""),
    noindex: boolean("noindex").notNull().default(false),
    /** Primary category = categories[0]; kept as a column for cheap filtering. */
    category: varchar("category", { length: 40 }).notNull(),
    categories: jsonb("categories").$type<string[]>().notNull().default([]),
    tags: jsonb("tags").$type<string[]>().notNull().default([]),
    authorName: varchar("author_name", { length: 120 }).notNull(),
    authorBio: text("author_bio").notNull().default(""),
    content: text("content").notNull().default(""),
    featuredImage: text("featured_image").notNull().default(""),
    featuredImageAlt: text("featured_image_alt").notNull().default(""),
    summary: jsonb("summary").$type<string[]>().notNull().default([]),
    readingTime: smallint("reading_time").notNull().default(1),
    status: articleStatus("status").notNull().default("draft"),
    intent: varchar("intent", { length: 20 }).notNull().default("informational"),
    isPillar: boolean("is_pillar").notNull().default(false),
    isHighlighted: boolean("is_highlighted").notNull().default(false),
    pillarId: integer("pillar_id"),
    seoScore: smallint("seo_score").notNull().default(0),
    /** Go-live time. For `scheduled`, the article becomes public once this passes. */
    publishedAt: timestamp("published_at", { withTimezone: true }),
    createdAt: timestamp("created_at", { withTimezone: true }).defaultNow().notNull(),
    updatedAt: timestamp("updated_at", { withTimezone: true }).defaultNow().notNull(),
  },
  (t) => [
    uniqueIndex("articles_lang_slug_uq").on(t.lang, t.slug),
    index("articles_status_published_idx").on(t.status, t.publishedAt),
    index("articles_category_idx").on(t.category),
    index("articles_translation_idx").on(t.translationKey),
  ],
);

export const articleBackups = pgTable(
  "article_backups",
  {
    id: serial("id").primaryKey(),
    type: varchar("type", { length: 16 }).notNull(), // auto | pre-delete | scheduled | manual
    slug: varchar("slug", { length: 200 }).notNull(),
    /** One article row, or { articles: [...] } for a full backup. */
    data: jsonb("data").notNull(),
    size: integer("size").notNull().default(0),
    createdAt: timestamp("created_at", { withTimezone: true }).defaultNow().notNull(),
  },
  (t) => [index("article_backups_type_created_idx").on(t.type, t.createdAt)],
);

export const media = pgTable(
  "media",
  {
    id: uuid("id").defaultRandom().primaryKey(),
    filename: varchar("filename", { length: 200 }).notNull(),
    mime: varchar("mime", { length: 40 }).notNull(),
    width: integer("width").notNull(),
    height: integer("height").notNull(),
    size: integer("size").notNull(),
    alt: text("alt").notNull().default(""),
    /** Where an imported picture came from ("old-site.com/wp-content/…"), so it is copied only once. */
    source: varchar("source", { length: 1000 }).notNull().default(""),
    bytes: bytea("bytes").notNull(),
    createdAt: timestamp("created_at", { withTimezone: true }).defaultNow().notNull(),
  },
  (t) => [index("media_created_idx").on(t.createdAt), index("media_source_idx").on(t.source).where(sql`source <> ''`)],
);

export const cmsApiKeys = pgTable(
  "cms_api_keys",
  {
    id: serial("id").primaryKey(),
    name: varchar("name", { length: 60 }).notNull(),
    keyPrefix: varchar("key_prefix", { length: 16 }).notNull(),
    keyHash: varchar("key_hash", { length: 64 }).notNull(),
    /** write: read and change content · read: only list and get. */
    scope: varchar("scope", { length: 10 }).notNull().default("write"),
    expiresAt: timestamp("expires_at", { withTimezone: true }),
    revoked: boolean("revoked").notNull().default(false),
    createdAt: timestamp("created_at", { withTimezone: true }).defaultNow().notNull(),
    lastUsedAt: timestamp("last_used_at", { withTimezone: true }),
  },
  (t) => [uniqueIndex("cms_api_keys_hash_uq").on(t.keyHash)],
);
