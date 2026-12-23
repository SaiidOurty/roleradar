-- Polaris CMS: posts, their backups, uploaded images and API keys. Slugs are unique per language; a post and its
-- translations share a translation_key. Languages are checked by the server (polaris.config.json).
CREATE TYPE "public"."article_status" AS ENUM('draft', 'scheduled', 'published');

CREATE TABLE "articles" (
	"id" serial PRIMARY KEY NOT NULL,
	"lang" varchar(10) DEFAULT 'en' NOT NULL,
	"slug" varchar(200) NOT NULL,
	"translation_key" varchar(120) DEFAULT '' NOT NULL,
	"title" varchar(200) NOT NULL,
	"excerpt" text DEFAULT '' NOT NULL,
	"meta_description" text DEFAULT '' NOT NULL,
	"focus_keyword" varchar(120) DEFAULT '' NOT NULL,
	"category" varchar(40) NOT NULL,
	"categories" jsonb DEFAULT '[]'::jsonb NOT NULL,
	"tags" jsonb DEFAULT '[]'::jsonb NOT NULL,
	"author_name" varchar(120) NOT NULL,
	"author_bio" text DEFAULT '' NOT NULL,
	"content" text DEFAULT '' NOT NULL,
	"featured_image" text DEFAULT '' NOT NULL,
	"featured_image_alt" text DEFAULT '' NOT NULL,
	"summary" jsonb DEFAULT '[]'::jsonb NOT NULL,
	"reading_time" smallint DEFAULT 1 NOT NULL,
	"status" "article_status" DEFAULT 'draft' NOT NULL,
	"intent" varchar(20) DEFAULT 'informational' NOT NULL,
	"is_pillar" boolean DEFAULT false NOT NULL,
	"is_highlighted" boolean DEFAULT false NOT NULL,
	"pillar_id" integer,
	"seo_score" smallint DEFAULT 0 NOT NULL,
	"published_at" timestamp with time zone,
	"created_at" timestamp with time zone DEFAULT now() NOT NULL,
	"updated_at" timestamp with time zone DEFAULT now() NOT NULL
);

CREATE TABLE "article_backups" (
	"id" serial PRIMARY KEY NOT NULL,
	"type" varchar(16) NOT NULL,
	"slug" varchar(200) NOT NULL,
	"data" jsonb NOT NULL,
	"size" integer DEFAULT 0 NOT NULL,
	"created_at" timestamp with time zone DEFAULT now() NOT NULL
);

CREATE TABLE "media" (
	"id" uuid PRIMARY KEY DEFAULT gen_random_uuid() NOT NULL,
	"filename" varchar(200) NOT NULL,
	"mime" varchar(40) NOT NULL,
	"width" integer NOT NULL,
	"height" integer NOT NULL,
	"size" integer NOT NULL,
	"alt" text DEFAULT '' NOT NULL,
	"bytes" "bytea" NOT NULL,
	"created_at" timestamp with time zone DEFAULT now() NOT NULL
);

CREATE TABLE "cms_api_keys" (
	"id" serial PRIMARY KEY NOT NULL,
	"name" varchar(60) NOT NULL,
	"key_prefix" varchar(16) NOT NULL,
	"key_hash" varchar(64) NOT NULL,
	"revoked" boolean DEFAULT false NOT NULL,
	"created_at" timestamp with time zone DEFAULT now() NOT NULL,
	"last_used_at" timestamp with time zone
);

CREATE UNIQUE INDEX "articles_lang_slug_uq" ON "articles" USING btree ("lang","slug");
CREATE INDEX "articles_status_published_idx" ON "articles" USING btree ("status","published_at");
CREATE INDEX "articles_category_idx" ON "articles" USING btree ("category");
CREATE INDEX "articles_translation_idx" ON "articles" USING btree ("translation_key");
CREATE INDEX "article_backups_type_created_idx" ON "article_backups" USING btree ("type","created_at");
CREATE INDEX "media_created_idx" ON "media" USING btree ("created_at");
CREATE UNIQUE INDEX "cms_api_keys_hash_uq" ON "cms_api_keys" USING btree ("key_hash");
