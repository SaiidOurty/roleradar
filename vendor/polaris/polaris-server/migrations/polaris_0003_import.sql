-- Polaris CMS import: remembers where a picture was copied from. Additive only.
ALTER TABLE "media" ADD COLUMN IF NOT EXISTS "source" varchar(1000) DEFAULT '' NOT NULL;
CREATE INDEX IF NOT EXISTS "media_source_idx" ON "media" USING btree ("source") WHERE source <> '';
