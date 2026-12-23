import { asLang } from "@cms/journal/config";
import { and, desc, eq, lt, sql } from "drizzle-orm";
import { getDb } from "@cms/db/client";
import { articleBackups, articles } from "@cms/db/schema";

/** Same four kinds as Polaris. auto: before every save · pre-delete · scheduled: nightly cron · manual. */
export const BACKUP_TYPES = ["pre-delete", "auto", "scheduled", "manual"] as const;
export type BackupType = (typeof BACKUP_TYPES)[number];

export interface BackupMeta {
  id: number;
  type: BackupType;
  slug: string;
  createdAt: string;
  size: number;
}

type ArticleRow = typeof articles.$inferSelect;

export async function saveBackup(type: BackupType, slug: string, data: unknown) {
  try {
    const json = JSON.stringify(data);
    const [row] = await getDb()
      .insert(articleBackups)
      .values({ type, slug: slug.slice(0, 200), data: JSON.parse(json), size: Buffer.byteLength(json) })
      .returning({ id: articleBackups.id });
    return row?.id ?? null;
  } catch (e) {
    console.error("[backup] save failed:", e);
    return null;
  }
}

export async function listBackups(type?: BackupType): Promise<BackupMeta[]> {
  const rows = await getDb()
    .select({ id: articleBackups.id, type: articleBackups.type, slug: articleBackups.slug, createdAt: articleBackups.createdAt, size: articleBackups.size })
    .from(articleBackups)
    .where(type ? eq(articleBackups.type, type) : undefined)
    .orderBy(desc(articleBackups.createdAt))
    .limit(1000);
  return rows.map((r) => ({ ...r, type: r.type as BackupType, createdAt: r.createdAt.toISOString() }));
}

export async function backupCounts(): Promise<Record<BackupType, number>> {
  const rows = await getDb()
    .select({ type: articleBackups.type, n: sql<number>`count(*)`.mapWith(Number) })
    .from(articleBackups)
    .groupBy(articleBackups.type);
  const out = { "pre-delete": 0, auto: 0, scheduled: 0, manual: 0 } as Record<BackupType, number>;
  for (const r of rows) if (r.type in out) out[r.type as BackupType] = r.n;
  return out;
}

export async function getBackup(id: number) {
  const [row] = await getDb().select().from(articleBackups).where(eq(articleBackups.id, id)).limit(1);
  return row ?? null;
}

export async function deleteBackup(id: number) {
  await getDb().delete(articleBackups).where(eq(articleBackups.id, id));
}

/** Prune auto backups older than `keepDays` (pre-delete, scheduled and manual are kept forever). */
export async function pruneAutoBackups(keepDays = 30) {
  const cutoff = new Date(Date.now() - keepDays * 86_400_000);
  await getDb()
    .delete(articleBackups)
    .where(and(eq(articleBackups.type, "auto"), lt(articleBackups.createdAt, cutoff)))
    .catch((e) => console.error("[backup] prune failed:", e));
}

export async function fullBackup(type: Extract<BackupType, "manual" | "scheduled">) {
  const rows = await getDb().select().from(articles);
  const id = await saveBackup(type, "full", { articles: rows });
  return { id, count: rows.length };
}

/**
 * Restore one article or a full snapshot. Upserts by (lang, slug) (ids are kept when free), so a full
 * restore brings every article back to that state but leaves articles created since untouched.
 */
export async function restoreBackup(id: number) {
  const b = await getBackup(id);
  if (!b) return null;
  const data = b.data as { articles?: unknown[] } | Record<string, unknown>;
  const list = (Array.isArray((data as { articles?: unknown[] }).articles) ? (data as { articles: unknown[] }).articles : [data]) as Record<string, unknown>[];
  const db = getDb();
  const restored: string[] = [];
  const errors: string[] = [];
  const target = [articles.lang, articles.slug];
  for (const raw of list) {
    try {
      const row = reviveRow(raw);
      const { id: _id, ...rest } = row;
      void _id;
      await db.insert(articles).values(row).onConflictDoUpdate({ target, set: { ...rest, updatedAt: new Date() } });
      restored.push(row.slug);
    } catch (e) {
      // A conflicting id (another article now owns it): retry without the id.
      try {
        const row = reviveRow(raw);
        const { id: _id, ...rest } = row;
        void _id;
        await db.insert(articles).values(rest).onConflictDoUpdate({ target, set: { ...rest, updatedAt: new Date() } });
        restored.push(row.slug);
      } catch {
        errors.push(`${String(raw["slug"])}: ${e instanceof Error ? e.message : "failed"}`);
      }
    }
  }
  await db.execute(sql`select setval(pg_get_serial_sequence('articles','id'), greatest((select max(id) from articles), 1))`);
  return { restored, errors };
}

/** JSON snapshot → insertable row (dates come back as strings; pre-lang snapshots default to en). */
function reviveRow(r: Record<string, unknown>): ArticleRow {
  const date = (v: unknown) => (v ? new Date(String(v)) : null);
  return {
    ...(r as unknown as ArticleRow),
    lang: asLang(r["lang"]),
    translationKey: typeof r["translationKey"] === "string" ? r["translationKey"] : "",
    publishedAt: date(r["publishedAt"]),
    createdAt: date(r["createdAt"]) ?? new Date(),
    updatedAt: date(r["updatedAt"]) ?? new Date(),
  };
}
