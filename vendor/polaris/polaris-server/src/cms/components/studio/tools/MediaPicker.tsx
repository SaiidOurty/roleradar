"use client";

/**
 * Media picker for the article editor: a native <dialog> (overlay backdrop, hairline edge, no shadow;
 * bottom sheet on phones, centred panel from md) with an upload drop zone over the library grid.
 *
 *   <MediaPicker open={open} onClose={() => setOpen(false)} onSelect={({ url, alt, width, height }) => …} />
 *
 * Pick a tile (or upload: a fresh upload is selected automatically), adjust the alt text, then Insert.
 * Double-clicking a tile inserts it straight away. After `onSelect` the picker calls `onClose` itself.
 */
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { cms } from "@cms/studio/client";
import { Icon } from "../icons";
import { buttonCls, inputCls } from "../ui";
import { DropZone, MediaTile, UploadQueue } from "./media-ui";
import { SearchField, Spinner } from "./shared";
import { useUploads, type MediaItem } from "./useUploads";

export interface MediaPickerSelection {
  url: string;
  alt: string;
  width: number;
  height: number;
}

export function MediaPicker({ open, onClose, onSelect }: { open: boolean; onClose(): void; onSelect(item: MediaPickerSelection): void }) {
  const ref = useRef<HTMLDialogElement>(null);
  const [items, setItems] = useState<MediaItem[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [selected, setSelected] = useState<MediaItem | null>(null);
  const [alt, setAlt] = useState("");
  const [q, setQ] = useState("");

  useEffect(() => {
    const d = ref.current;
    if (!d) return;
    if (open && !d.open) d.showModal();
    if (!open && d.open) d.close();
  }, [open]);

  const load = useCallback(async () => {
    setError(null);
    try {
      const r = await cms<{ media: MediaItem[] }>("/api/cms/media", { action: "list" });
      setItems(r.media);
    } catch (e) {
      setError(e instanceof Error ? e.message : "Could not load the library");
    }
  }, []);

  // Refresh each time it opens (the library may have changed on the Media page).
  useEffect(() => {
    if (open) {
      void load();
      setSelected(null);
      setAlt("");
      setQ("");
    }
  }, [open, load]);

  const pick = (it: MediaItem) => {
    setSelected(it);
    setAlt(it.alt || "");
  };

  const onUploaded = useCallback((it: MediaItem) => {
    setItems((list) => [it, ...(list ?? []).filter((x) => x.id !== it.id)]);
    setSelected(it);
    setAlt(it.alt || "");
  }, []);
  const { jobs, upload, dismiss } = useUploads(onUploaded);
  const uploading = jobs.some((j) => j.status === "uploading");

  const visible = useMemo(() => {
    const n = q.trim().toLowerCase();
    return (items ?? []).filter((it) => !n || it.filename.toLowerCase().includes(n) || it.alt.toLowerCase().includes(n));
  }, [items, q]);

  function insert(it: MediaItem | null = selected, altText = alt) {
    if (!it) return;
    onSelect({ url: it.url, alt: altText.trim(), width: it.width, height: it.height });
    onClose();
  }

  return (
    <dialog
      ref={ref}
      aria-labelledby="media-picker-title"
      onClose={onClose}
      onClick={(e) => {
        if (e.target === e.currentTarget) onClose();
      }}
      className="mx-0 mb-0 mt-auto h-[min(88dvh,760px)] max-h-none w-full max-w-none animate-[sheet-up_260ms_var(--ease-quiet)] border-0 border-t border-line bg-bg p-0 text-ink backdrop:bg-[var(--overlay)] md:m-auto md:h-[min(84dvh,760px)] md:w-[min(960px,calc(100%-4rem))] md:rounded-md md:border"
    >
      {open && (
        <div className="flex h-full flex-col">
          <div className="flex items-center justify-between gap-3 border-b border-line px-5 py-3.5">
            <h2 id="media-picker-title" className="font-display text-xl">
              Media library
            </h2>
            <button type="button" onClick={onClose} aria-label="Close media library" className="grid size-9 place-items-center rounded-sm text-ink-2 hover:bg-sunken hover:text-ink">
              <Icon name="close" size={18} />
            </button>
          </div>

          <div className="min-h-0 flex-1 space-y-4 overflow-y-auto overscroll-contain px-5 py-4">
            <DropZone compact onFiles={(f) => void upload(f)} />
            <UploadQueue jobs={jobs.filter((j) => j.status !== "done")} onDismiss={dismiss} />

            <div className="flex items-center justify-between gap-3">
              <SearchField value={q} onChange={setQ} placeholder="Filter by file name or alt…" className="w-full sm:w-72" />
              <span className="tnum shrink-0 text-xs text-ink-3">{items ? `${visible.length} image${visible.length === 1 ? "" : "s"}` : ""}</span>
            </div>

            {error ? (
              <p className="text-sm text-danger" role="alert">
                {error}{" "}
                <button type="button" onClick={() => void load()} className="underline underline-offset-4">
                  Retry
                </button>
              </p>
            ) : !items ? (
              <div className="flex items-center gap-2 py-8 text-sm text-ink-3">
                <Spinner /> Loading library…
              </div>
            ) : !visible.length ? (
              <p className="py-8 text-center text-sm text-ink-3">{items.length ? "No images match." : "No images yet. Upload one above."}</p>
            ) : (
              <div className="grid grid-cols-2 gap-2.5 sm:grid-cols-3 lg:grid-cols-5">
                {visible.map((it) => (
                  <div key={it.id} onDoubleClick={() => insert(it, it.alt || "")}>
                    <MediaTile item={it} selected={selected?.id === it.id} onSelect={() => pick(it)} />
                  </div>
                ))}
              </div>
            )}
          </div>

          <div className="flex flex-col gap-2 border-t border-line px-5 py-3 sm:flex-row sm:items-center">
            <label className="min-w-0 flex-1">
              <span className="sr-only">Alt text</span>
              <input
                value={alt}
                onChange={(e) => setAlt(e.target.value)}
                onKeyDown={(e) => e.key === "Enter" && insert()}
                disabled={!selected}
                placeholder={selected ? "Alt text: describe the image for screen readers and search" : "Select an image"}
                className={inputCls}
              />
            </label>
            <div className="flex shrink-0 justify-end gap-2">
              <button type="button" className={buttonCls("ghost")} onClick={onClose}>
                Cancel
              </button>
              <button type="button" className={buttonCls("primary")} disabled={!selected || uploading} onClick={() => insert()}>
                <Icon name="image" size={14} /> Insert image
              </button>
            </div>
          </div>
        </div>
      )}
    </dialog>
  );
}
