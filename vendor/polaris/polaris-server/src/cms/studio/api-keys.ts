import crypto from "node:crypto";
import { and, desc, eq, gt, isNull, or } from "drizzle-orm";
import { getDb } from "@cms/db/client";
import { cmsApiKeys } from "@cms/db/schema";

export type KeyScope = "read" | "write";

export interface ApiKeyRecord {
  id: number;
  name: string;
  keyPrefix: string;
  scope: KeyScope;
  expiresAt: string | null;
  revoked: boolean;
  createdAt: string;
  lastUsedAt: string | null;
}

const sha256 = (s: string) => crypto.createHash("sha256").update(s).digest("hex");
export const KEY_PREFIX = "sc_";

/** Application password: sc_<40 hex>. The raw key is returned once and only its hash is stored. */
export function generateKey() {
  const raw = KEY_PREFIX + crypto.randomBytes(20).toString("hex");
  return { raw, prefix: raw.slice(0, 11), hash: sha256(raw) };
}

const toRecord = (r: typeof cmsApiKeys.$inferSelect): ApiKeyRecord => ({
  id: r.id,
  name: r.name,
  keyPrefix: r.keyPrefix,
  scope: r.scope === "write" ? "write" : "read",
  expiresAt: r.expiresAt?.toISOString() ?? null,
  revoked: r.revoked,
  createdAt: r.createdAt.toISOString(),
  lastUsedAt: r.lastUsedAt?.toISOString() ?? null,
});

export async function createApiKey(name: string, scope: KeyScope = "write", days = 0) {
  const { raw, prefix, hash } = generateKey();
  const [row] = await getDb()
    .insert(cmsApiKeys)
    .values({ name: name.trim().slice(0, 60) || "Untitled", keyPrefix: prefix, keyHash: hash, scope, expiresAt: days > 0 ? new Date(Date.now() + days * 86_400_000) : null })
    .returning();
  if (!row) throw new Error("Could not create the key");
  return { raw, record: toRecord(row) };
}

export async function listApiKeys() {
  const rows = await getDb().select().from(cmsApiKeys).orderBy(desc(cmsApiKeys.createdAt));
  return rows.map(toRecord);
}

export async function revokeApiKey(id: number) {
  await getDb().update(cmsApiKeys).set({ revoked: true }).where(eq(cmsApiKeys.id, id));
}

export async function verifyApiKey(raw: string, need: KeyScope = "write") {
  if (!raw.startsWith(KEY_PREFIX)) return false;
  const db = getDb();
  const [row] = await db
    .select({ id: cmsApiKeys.id, scope: cmsApiKeys.scope })
    .from(cmsApiKeys)
    .where(and(eq(cmsApiKeys.keyHash, sha256(raw)), eq(cmsApiKeys.revoked, false), or(isNull(cmsApiKeys.expiresAt), gt(cmsApiKeys.expiresAt, new Date()))))
    .limit(1);
  if (!row || (need === "write" && row.scope !== "write")) return false;
  void db.update(cmsApiKeys).set({ lastUsedAt: new Date() }).where(eq(cmsApiKeys.id, row.id)).catch(() => {});
  return true;
}
