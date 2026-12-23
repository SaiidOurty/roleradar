import { cmsAction, fail, json } from "@cms/studio/route";
import { BACKUP_TYPES, backupCounts, deleteBackup, fullBackup, getBackup, listBackups, restoreBackup, type BackupType } from "@cms/studio/backup.server";
import { revalidateJournal } from "@cms/journal/articles.write.server";

export const prerender = false;

/** Backups: list · counts · full-backup · download · restore · delete. A key can never restore or delete one. */
export const POST = cmsAction(async (_ctx, body) => {
  const id = Number(body.id);
  switch (body.action) {
    case "list": {
      const type = BACKUP_TYPES.includes(body.type as BackupType) ? (body.type as BackupType) : undefined;
      const [backups, counts] = await Promise.all([listBackups(type), backupCounts()]);
      return json({ backups, counts });
    }
    case "full-backup": {
      const r = await fullBackup("manual");
      return json({ ok: true, ...r });
    }
    case "download": {
      const b = await getBackup(id);
      return b ? json({ snapshot: b.data, meta: { id: b.id, type: b.type, slug: b.slug, createdAt: b.createdAt } }) : fail("Backup not found", 404);
    }
    case "restore": {
      const r = await restoreBackup(id);
      if (!r) return fail("Backup not found", 404);
      revalidateJournal(r.restored);
      if (r.errors.length) return json({ ok: false, restored: r.restored.length, error: r.errors.join("; ") }, 500);
      return json({ ok: true, restored: r.restored.length });
    }
    case "delete":
      await deleteBackup(id);
      return json({ ok: true });
    default:
      return fail("Unknown action");
  }
}, { sessionActions: ["restore", "delete"], readActions: ["list"] });
