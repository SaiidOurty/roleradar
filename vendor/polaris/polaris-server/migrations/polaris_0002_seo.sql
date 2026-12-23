-- Polaris CMS SEO: per-article search settings, redirects and the log of missing pages. Additive only.
ALTER TABLE "articles" ADD COLUMN IF NOT EXISTS "seo_title" varchar(200) DEFAULT '' NOT NULL;
ALTER TABLE "articles" ADD COLUMN IF NOT EXISTS "canonical_url" varchar(500) DEFAULT '' NOT NULL;
ALTER TABLE "articles" ADD COLUMN IF NOT EXISTS "noindex" boolean DEFAULT false NOT NULL;

CREATE TABLE IF NOT EXISTS "cms_redirects" (
	"id" serial PRIMARY KEY NOT NULL,
	"from_path" varchar(500) NOT NULL,
	"to_url" varchar(1000) NOT NULL,
	"code" smallint DEFAULT 301 NOT NULL,
	"auto" boolean DEFAULT false NOT NULL,
	"hits" integer DEFAULT 0 NOT NULL,
	"last_hit_at" timestamp with time zone,
	"created_at" timestamp with time zone DEFAULT now() NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS "cms_redirects_from_uq" ON "cms_redirects" USING btree ("from_path");

CREATE TABLE IF NOT EXISTS "cms_not_found" (
	"path" varchar(500) PRIMARY KEY NOT NULL,
	"hits" integer DEFAULT 1 NOT NULL,
	"referrer" varchar(500) DEFAULT '' NOT NULL,
	"first_at" timestamp with time zone DEFAULT now() NOT NULL,
	"last_at" timestamp with time zone DEFAULT now() NOT NULL
);
CREATE INDEX IF NOT EXISTS "cms_not_found_last_idx" ON "cms_not_found" USING btree ("last_at");
