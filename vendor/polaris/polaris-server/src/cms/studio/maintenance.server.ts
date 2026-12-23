import { and, desc, eq, lte, sql } from "drizzle-orm";
import { getDb } from "@cms/db/client";
import { articleBackups, articles } from "@cms/db/schema";
import { articleHref, asLang } from "@cms/journal/config";
import { fullBackup } from "./backup.server";
import { pingIndexNow } from "./indexing.server";

/**
 * Housekeeping that needs no cron. Scheduled posts are public from their publish time anyway (every
 * query uses liveWhere()); this flips their status to `published` and pings IndexNow for them, and
 * takes the nightly full backup when the last one is over a day old. Triggered by server requests,
 * at most once every 10 minutes per process, never awaited, never throws.
 * GET /api/cron/daily (CRON_SECRET) does the same on demand.
 */
const EVERY_MS = 10 * 60 * 1000;
let last = 0;
let running = false;

export async function promoteDue() {
  const due = await getDb()
    .update(articles)
    .set({ status: "published", updatedAt: new Date() })
    .where(and(eq(articles.status, "scheduled"), lte(articles.publishedAt, sql`now()`)))
    .returning({ slug: articles.slug, lang: articles.lang });
  if (due.length) pingIndexNow(due.map((d) => articleHref(d.slug, asLang(d.lang))));
  return due.map((d) => `${d.lang}/${d.slug}`);
}

async function backupIfStale() {
  const [row] = await getDb()
    .select({ at: articleBackups.createdAt })
    .from(articleBackups)
    .where(eq(articleBackups.type, "scheduled"))
    .orderBy(desc(articleBackups.createdAt))
    .limit(1);
  if (!row || Date.now() - row.at.getTime() > 24 * 3600 * 1000) await fullBackup("scheduled");
}

export function maintenanceTick() {
  if (!process.env["DATABASE_URL"] || running || Date.now() - last < EVERY_MS) return;
  last = Date.now();
  running = true;
  void (async () => {
    try {
      await promoteDue();
      await backupIfStale();
    } catch (e) {
      console.warn("[maintenance]", e instanceof Error ? e.message : e);
    } finally {
      running = false;
    }
  })();
}
