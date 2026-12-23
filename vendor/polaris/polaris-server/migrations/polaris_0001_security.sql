-- Polaris CMS security: revocable admin sessions, a sign-in log, and scope + expiry on API keys.
-- Additive only: existing API keys keep working (scope "write", no expiry). Every admin signs in once more.
CREATE TABLE IF NOT EXISTS "studio_sessions" (
	"id" serial PRIMARY KEY NOT NULL,
	"token_hash" varchar(64) NOT NULL,
	"credential" varchar(64) NOT NULL,
	"ip" varchar(64) DEFAULT '' NOT NULL,
	"user_agent" varchar(300) DEFAULT '' NOT NULL,
	"created_at" timestamp with time zone DEFAULT now() NOT NULL,
	"last_seen_at" timestamp with time zone DEFAULT now() NOT NULL,
	"expires_at" timestamp with time zone NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS "studio_sessions_token_uq" ON "studio_sessions" USING btree ("token_hash");

CREATE TABLE IF NOT EXISTS "studio_logins" (
	"id" serial PRIMARY KEY NOT NULL,
	"ip" varchar(64) DEFAULT '' NOT NULL,
	"user_agent" varchar(300) DEFAULT '' NOT NULL,
	"ok" boolean DEFAULT false NOT NULL,
	"created_at" timestamp with time zone DEFAULT now() NOT NULL
);
CREATE INDEX IF NOT EXISTS "studio_logins_ip_created_idx" ON "studio_logins" USING btree ("ip","created_at");
CREATE INDEX IF NOT EXISTS "studio_logins_created_idx" ON "studio_logins" USING btree ("created_at");

ALTER TABLE "cms_api_keys" ADD COLUMN IF NOT EXISTS "scope" varchar(10) DEFAULT 'write' NOT NULL;
ALTER TABLE "cms_api_keys" ADD COLUMN IF NOT EXISTS "expires_at" timestamp with time zone;
