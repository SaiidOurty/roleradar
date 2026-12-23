"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import { cms } from "@cms/studio/client";
import { Icon, type StudioIconName } from "../icons";
import { Empty, Notice, Stat, Tag, buttonCls, fmtBytes, fmtDate } from "../ui";
import { IconButton, Modal, SearchField, Spinner, ToastProvider, useToast } from "./shared";

const TYPES = ["pre-delete", "auto", "scheduled", "manual"] as const;
type BackupType = (typeof TYPES)[number];
interface BackupMeta {
  id: number;
  type: BackupType;
  slug: string;
  createdAt: string;
  size: number;
}
const META: Record<BackupType, { label: string; icon: StudioIconName; hint: string }> = {
  "pre-delete": { label: "Pre-delete", icon: "trash", hint: "taken before an article is deleted" },
  auto: { label: "Auto", icon: "refresh", hint: "before every save" },
  scheduled: { label: "Scheduled", icon: "calendar", hint: "nightly full snapshot" },
  manual: { label: "Manual", icon: "backups", hint: "taken on demand" },
};

export function BackupManager() {
  return (
    <ToastProvider>
      <Backups />
    </ToastProvider>
  );
}

function Backups() {
  const toast = useToast();
  const [type, setType] = useState<BackupType | null>(null);
  const [backups, setBackups] = useState<BackupMeta[]>([]);
  const [counts, setCounts] = useState<Record<BackupType, number> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [q, setQ] = useState("");
  const [busy, setBusy] = useState<string | null>(null);
  const [preview, setPreview] = useState<{ meta: BackupMeta; json: string } | null>(null);
  const [previewLoading, setPreviewLoading] = useState<number | null>(null);
  const [confirm, setConfirm] = useState<{ kind: "restore" | "delete"; meta: BackupMeta } | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      // Counts come from the server for all types, so they stay right while a type filter is on.
      const r = await cms<{ backups: BackupMeta[]; counts: Record<BackupType, number> }>("/api/cms/backup", { action: "list", ...(type ? { type } : {}) });
      setBackups(r.backups);
      setCounts(r.counts);
    } catch (e) {
      setError(e instanceof Error ? e.message : "Could not load backups");
    } finally {
      setLoading(false);
    }
  }, [type]);

  useEffect(() => {
    void load();
  }, [load]);

  const visible = useMemo(() => {
    const n = q.trim().toLowerCase();
    if (!n) return backups;
    return backups.filter((b) => b.slug.toLowerCase().includes(n) || b.createdAt.includes(n) || fmtDate(b.createdAt, true).toLowerCase().includes(n));
  }, [backups, q]);

  async function backupAll() {
    setBusy("full");
    try {
      const r = await cms<{ count: number }>("/api/cms/backup", { action: "full-backup" });
      toast("success", `Backed up ${r.count} article${r.count === 1 ? "" : "s"}`);
      await load();
    } catch (e) {
      toast("error", e instanceof Error ? e.message : "Backup failed");
    } finally {
      setBusy(null);
    }
  }

  async function openPreview(meta: BackupMeta) {
    setPreviewLoading(meta.id);
    try {
      const r = await cms<{ snapshot: unknown }>("/api/cms/backup", { action: "download", id: meta.id });
      setPreview({ meta, json: JSON.stringify(r.snapshot, null, 2) });
    } catch (e) {
      toast("error", e instanceof Error ? e.message : "Could not open backup");
    } finally {
      setPreviewLoading(null);
    }
  }

  function download(meta: BackupMeta, json: string) {
    const blob = new Blob([json], { type: "application/json" });
    const a = document.createElement("a");
    a.href = URL.createObjectURL(blob);
    a.download = `backup-${meta.slug}-${meta.type}-${meta.createdAt.slice(0, 19).replace(/[:T]/g, "-")}.json`;
    a.click();
    setTimeout(() => URL.revokeObjectURL(a.href), 1000);
  }

  async function runConfirm() {
    if (!confirm) return;
    const { kind, meta } = confirm;
    setBusy(`${kind}-${meta.id}`);
    try {
      if (kind === "restore") {
        const r = await cms<{ restored: number }>("/api/cms/backup", { action: "restore", id: meta.id });
        toast("success", `Restored ${r.restored} article${r.restored === 1 ? "" : "s"}`);
      } else {
        await cms("/api/cms/backup", { action: "delete", id: meta.id });
        setBackups((b) => b.filter((x) => x.id !== meta.id));
        setCounts((c) => (c ? { ...c, [meta.type]: Math.max(0, c[meta.type] - 1) } : c));
        toast("success", "Backup deleted");
      }
      setConfirm(null);
    } catch (e) {
      toast("error", e instanceof Error ? e.message : `${kind === "restore" ? "Restore" : "Delete"} failed`);
    } finally {
      setBusy(null);
    }
  }

  const isFull = (m: BackupMeta) => m.slug === "full";
  const total = counts ? TYPES.reduce((s, t) => s + counts[t], 0) : 0;

  return (
    <div className="space-y-6">
      <div className="st-nums">
        {TYPES.map((t) => (
          <Stat
            key={t}
            label={META[t].label}
            value={counts ? counts[t] : "-"}
            hint={META[t].hint}
            active={type === t}
            onClickProps={{ onClick: () => setType(type === t ? null : t), "aria-pressed": type === t }}
          />
        ))}
      </div>

      <div className="flex flex-wrap items-center gap-3">
        <SearchField value={q} onChange={setQ} placeholder="Filter by slug or date…" className="w-full sm:w-80" />
        <p className="tnum mr-auto text-xs text-ink-3">
          {type ? (
            <>
              {META[type].label}: {backups.length} of {total} ·{" "}
              <button type="button" className="text-accent underline-offset-4 hover:underline" onClick={() => setType(null)}>
                Show all
              </button>
            </>
          ) : (
            `${total} backups`
          )}
          {q && ` · ${visible.length} match${visible.length === 1 ? "" : "es"}`}
        </p>
        <div className="flex items-center gap-2">
          <IconButton icon="refresh" label="Refresh" onClick={() => void load()} spin={loading} />
          <button type="button" className={buttonCls("primary")} onClick={() => void backupAll()} disabled={busy === "full"}>
            <Icon name="backups" size={14} />
            {busy === "full" ? "Backing up…" : "Back up everything now"}
          </button>
        </div>
      </div>

      {error && <Notice tone="error">{error}</Notice>}

      {!loading && !visible.length ? (
        <Empty title={backups.length ? "Nothing matches" : "No backups yet"}>
          {backups.length ? "Try another slug or date." : "Every save takes an automatic backup, and you can snapshot every article at once with Back up everything now."}
        </Empty>
      ) : (
        <div className={`overflow-hidden st-card ${loading ? "is-loading" : ""}`} aria-busy={loading}>
          <table className="hidden w-full text-sm md:table">
            <thead>
              <tr className="border-b border-line text-left">
                <th className="label w-36 px-4 py-2.5 font-medium">Type</th>
                <th className="label px-4 py-2.5 font-medium">Article</th>
                <th className="label w-48 px-4 py-2.5 font-medium">Date</th>
                <th className="label w-24 px-4 py-2.5 text-right font-medium">Size</th>
                <th className="w-36 px-4 py-2.5">
                  <span className="sr-only">Actions</span>
                </th>
              </tr>
            </thead>
            <tbody className="divide-y divide-line">
              {visible.map((b) => (
                <tr key={b.id} className="hover:bg-sunken">
                  <td className="px-4 py-2">
                    <Tag icon={META[b.type].icon}>{META[b.type].label}</Tag>
                  </td>
                  <td className="max-w-0 px-4 py-2">
                    <span className={`block truncate ${isFull(b) ? "font-medium text-ink" : "font-mono text-[0.78rem] text-ink"}`}>{isFull(b) ? "All articles" : b.slug}</span>
                  </td>
                  <td className="tnum whitespace-nowrap px-4 py-2 text-ink-2">{fmtDate(b.createdAt, true)}</td>
                  <td className="tnum whitespace-nowrap px-4 py-2 text-right text-ink-2">{fmtBytes(b.size)}</td>
                  <td className="px-4 py-1.5">
                    <Actions b={b} onPreview={openPreview} onConfirm={setConfirm} previewLoading={previewLoading} />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          <ul className="divide-y divide-line md:hidden">
            {visible.map((b) => (
              <li key={b.id} className="flex items-center gap-3 px-4 py-3">
                <div className="min-w-0 flex-1">
                  <div className="flex items-center gap-2">
                    <Tag icon={META[b.type].icon}>{META[b.type].label}</Tag>
                    <span className="tnum text-xs text-ink-3">{fmtBytes(b.size)}</span>
                  </div>
                  <p className={`mt-1 truncate ${isFull(b) ? "text-sm font-medium" : "font-mono text-[0.78rem]"} text-ink`}>{isFull(b) ? "All articles" : b.slug}</p>
                  <p className="tnum text-xs text-ink-3">{fmtDate(b.createdAt, true)}</p>
                </div>
                <Actions b={b} onPreview={openPreview} onConfirm={setConfirm} previewLoading={previewLoading} />
              </li>
            ))}
          </ul>
        </div>
      )}

      <p className="text-xs text-ink-3">Auto backups older than 30 days are pruned automatically · pre-delete, scheduled and manual backups are kept until you delete them.</p>

      <Modal
        open={!!preview}
        onClose={() => setPreview(null)}
        size="lg"
        title={preview ? (isFull(preview.meta) ? "All articles" : preview.meta.slug) : ""}
        footer={
          preview && (
            <>
              <span className="tnum mr-auto text-xs text-ink-3">
                {META[preview.meta.type].label} · {fmtDate(preview.meta.createdAt, true)} · {fmtBytes(preview.meta.size)}
              </span>
              <button type="button" className={buttonCls("outline")} onClick={() => download(preview.meta, preview.json)}>
                <Icon name="download" size={14} /> Download JSON
              </button>
              <button type="button" className={buttonCls("primary")} onClick={() => setPreview(null)}>
                Close
              </button>
            </>
          )
        }
      >
        <pre className="overflow-x-auto whitespace-pre rounded-sm bg-sunken p-3 font-mono text-[0.72rem] leading-relaxed text-ink-2">{preview?.json}</pre>
      </Modal>

      <Modal
        open={!!confirm}
        onClose={() => setConfirm(null)}
        size="sm"
        title={confirm?.kind === "restore" ? "Restore this backup?" : "Delete this backup?"}
        footer={
          confirm && (
            <>
              <button type="button" className={buttonCls("ghost")} onClick={() => setConfirm(null)}>
                Cancel
              </button>
              <button type="button" className={buttonCls(confirm.kind === "restore" ? "primary" : "danger")} disabled={!!busy} onClick={() => void runConfirm()}>
                {busy ? <Spinner /> : <Icon name={confirm.kind === "restore" ? "restore" : "trash"} size={14} />}
                {confirm.kind === "restore" ? "Restore" : "Delete backup"}
              </button>
            </>
          )
        }
      >
        {confirm && (
          <div className="space-y-2 text-sm text-ink-2">
            {confirm.kind === "restore" ? (
              <>
                <p>
                  This overwrites the current version of{" "}
                  {isFull(confirm.meta) ? (
                    <strong className="font-medium text-ink">every article in the snapshot</strong>
                  ) : (
                    <code className="rounded-sm bg-sunken px-1 font-mono text-[0.78rem] text-ink">{confirm.meta.slug}</code>
                  )}{" "}
                  with the copy from {fmtDate(confirm.meta.createdAt, true)}, including its status. It cannot be undone.
                </p>
                {isFull(confirm.meta) && <p>Articles created after this snapshot are left as they are.</p>}
              </>
            ) : (
              <p>
                The {META[confirm.meta.type].label.toLowerCase()} backup of {isFull(confirm.meta) ? "all articles" : <code className="font-mono text-[0.78rem] text-ink">{confirm.meta.slug}</code>} from{" "}
                {fmtDate(confirm.meta.createdAt, true)} is removed permanently.
              </p>
            )}
          </div>
        )}
      </Modal>
    </div>
  );
}

function Actions({
  b,
  onPreview,
  onConfirm,
  previewLoading,
}: {
  b: BackupMeta;
  onPreview: (b: BackupMeta) => void;
  onConfirm: (c: { kind: "restore" | "delete"; meta: BackupMeta }) => void;
  previewLoading: number | null;
}) {
  return (
    <div className="flex items-center justify-end gap-0.5">
      <IconButton icon="eye" label="Preview" onClick={() => onPreview(b)} spin={false} disabled={previewLoading === b.id} />
      <IconButton icon="restore" label="Restore" onClick={() => onConfirm({ kind: "restore", meta: b })} />
      <button
        type="button"
        onClick={() => onConfirm({ kind: "delete", meta: b })}
        aria-label="Delete backup"
        title="Delete backup"
        className="grid size-8 place-items-center rounded-sm text-ink-3 hover:bg-sunken hover:text-danger"
      >
        <Icon name="trash" size={15} />
      </button>
    </div>
  );
}
