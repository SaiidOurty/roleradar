"use client";

import { useCallback, useMemo, useState } from "react";
import { site } from "@cms/site";
import { cms } from "@cms/studio/client";
import { Icon } from "../icons";
import { Empty, Notice, fmtBytes } from "../ui";
import { DropZone, MediaTile, UploadQueue } from "./media-ui";
import { SearchField, Spinner, useCopy } from "./shared";
import { useUploads, type MediaItem } from "./useUploads";

export type MediaUsage = Record<string, { id: number; title: string }[]>;

export function MediaLibrary({ initial, usage, loadError }: { initial: MediaItem[]; usage: MediaUsage; loadError?: string | undefined }) {
  const [items, setItems] = useState(initial);
  const [error, setError] = useState<string | null>(loadError ?? null);
  const [busy, setBusy] = useState<string | null>(null);
  const [q, setQ] = useState("");
  const { copied, copy } = useCopy();

  const onUploaded = useCallback((it: MediaItem) => setItems((list) => [it, ...list.filter((x) => x.id !== it.id)]), []);
  const { jobs, upload, dismiss, clearFinished } = useUploads(onUploaded);

  async function remove(it: MediaItem) {
    setBusy(it.id);
    try {
      await cms("/api/cms/media", { action: "delete", id: it.id });
      setItems((list) => list.filter((x) => x.id !== it.id));
    } catch (e) {
      setError(e instanceof Error ? e.message : "Delete failed");
    } finally {
      setBusy(null);
    }
  }

  const visible = useMemo(() => {
    const n = q.trim().toLowerCase();
    return items.filter((it) => !n || it.filename.toLowerCase().includes(n) || it.alt.toLowerCase().includes(n));
  }, [items, q]);
  const totalBytes = items.reduce((s, it) => s + it.size, 0);
  const finished = jobs.filter((j) => j.status !== "uploading").length;

  return (
    <div className="space-y-5">
      <DropZone onFiles={(f) => void upload(f)} />
      {jobs.length > 0 && (
        <div className="space-y-2">
          <UploadQueue jobs={jobs} onDismiss={dismiss} />
          {finished > 1 && (
            <button type="button" onClick={clearFinished} className="text-xs text-ink-3 underline-offset-4 hover:text-ink hover:underline">
              Clear finished
            </button>
          )}
        </div>
      )}

      {error && <Notice tone="error">{error}</Notice>}

      <div className="flex flex-wrap items-center justify-between gap-3">
        <SearchField value={q} onChange={setQ} placeholder="Filter by file name or alt…" className="w-full sm:w-80" />
        <span className="tnum text-xs text-ink-3">
          {items.length} image{items.length === 1 ? "" : "s"} · {fmtBytes(totalBytes)}
          {q && ` · ${visible.length} shown`}
        </span>
      </div>

      {!visible.length ? (
        <Empty title={items.length ? "No images match" : "No images yet"}>
          {items.length ? "Try another file name." : "Upload featured images and in-article photos here; they're served from this site as WebP."}
        </Empty>
      ) : (
        <div className="grid grid-cols-2 gap-3 sm:grid-cols-3 lg:grid-cols-4 xl:grid-cols-5">
          {visible.map((it) => {
            const md = `![${it.alt || it.filename.replace(/\.webp$/, "").replace(/-/g, " ")}](${it.url})`;
            return (
              <MediaTile key={it.id} item={it}>
                <TileActions
                  used={usage[it.id] ?? []}
                  busy={busy === it.id}
                  copiedUrl={copied === `url-${it.id}`}
                  copiedMd={copied === `md-${it.id}`}
                  onCopyUrl={() => void copy(`${site.url}${it.url}`, `url-${it.id}`)}
                  onCopyMd={() => void copy(md, `md-${it.id}`)}
                  onDelete={() => remove(it)}
                  urlTitle={`Copy ${site.url}${it.url}`}
                  mdTitle={`Copy ${md}`}
                />
              </MediaTile>
            );
          })}
        </div>
      )}
      <p className="text-xs text-ink-3">&ldquo;In use&rdquo; counts articles (drafts included) whose body or featured image points at the file. Deleting an image that is in use breaks it there.</p>
    </div>
  );
}

function TileActions(p: {
  used: { id: number; title: string }[];
  busy: boolean;
  copiedUrl: boolean;
  copiedMd: boolean;
  onCopyUrl: () => void;
  onCopyMd: () => void;
  onDelete: () => Promise<void>;
  urlTitle: string;
  mdTitle: string;
}) {
  const [armed, setArmed] = useState(false);
  const btn = "inline-flex items-center gap-1 rounded-sm px-1.5 py-1 text-[0.72rem] font-medium hover:bg-sunken";
  return (
    <div className="mt-1 border-t border-line px-0.5 pt-1">
      {p.used.length > 0 && (
        <p className="truncate px-1 pb-1 text-[0.6875rem] text-ink-2" title={p.used.map((u) => u.title).join(", ")}>
          In use: {p.used.length === 1 ? p.used[0]!.title : `${p.used.length} articles`}
        </p>
      )}
      {armed ? (
        <div className="flex items-center gap-1 py-0.5">
          <span className="mr-auto px-1 text-[0.72rem] text-ink-2">{p.used.length ? "Still in use. Delete?" : "Delete?"}</span>
          <button type="button" disabled={p.busy} onClick={async () => { await p.onDelete(); setArmed(false); }} className={`${btn} text-danger`}>
            {p.busy ? <Spinner size={12} /> : <Icon name="trash" size={12} />} Delete
          </button>
          <button type="button" onClick={() => setArmed(false)} className={`${btn} text-ink-2`}>
            Cancel
          </button>
        </div>
      ) : (
        <div className="flex items-center gap-0.5">
          <button type="button" onClick={p.onCopyUrl} className={`${btn} ${p.copiedUrl ? "text-positive" : "text-ink-2 hover:text-ink"}`} title={p.urlTitle}>
            <Icon name={p.copiedUrl ? "check" : "link"} size={12} />
            {p.copiedUrl ? "Copied" : "URL"}
          </button>
          <button type="button" onClick={p.onCopyMd} className={`${btn} ${p.copiedMd ? "text-positive" : "text-ink-2 hover:text-ink"}`} title={p.mdTitle}>
            <Icon name={p.copiedMd ? "check" : "copy"} size={12} />
            {p.copiedMd ? "Copied" : "Markdown"}
          </button>
          <button type="button" onClick={() => setArmed(true)} aria-label="Delete image" title="Delete image" className="ml-auto grid size-7 place-items-center rounded-sm text-ink-3 hover:bg-sunken hover:text-danger">
            <Icon name="trash" size={14} />
          </button>
        </div>
      )}
    </div>
  );
}
