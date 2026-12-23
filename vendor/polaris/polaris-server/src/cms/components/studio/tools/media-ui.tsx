"use client";

/* eslint-disable @next/next/no-img-element -- library thumbnails are our own /media URLs, already WebP and sized */
import { useRef, useState, type ReactNode } from "react";
import { Icon } from "../icons";
import { fmtBytes, fmtDate } from "../ui";
import { ACCEPT, type MediaItem, type UploadJob } from "./useUploads";

/** Click or drop images here. Also accepts paste when focused. */
export function DropZone({ onFiles, compact, disabled }: { onFiles: (files: File[]) => void; compact?: boolean; disabled?: boolean }) {
  const input = useRef<HTMLInputElement>(null);
  const [over, setOver] = useState(false);
  const take = (list: FileList | null | undefined) => {
    const files = Array.from(list ?? []).filter((f) => !f.type || f.type.startsWith("image/"));
    if (files.length) onFiles(files);
  };
  return (
    <div
      role="button"
      tabIndex={0}
      aria-disabled={disabled}
      onClick={() => !disabled && input.current?.click()}
      onKeyDown={(e) => {
        if ((e.key === "Enter" || e.key === " ") && !disabled) {
          e.preventDefault();
          input.current?.click();
        }
      }}
      onDragOver={(e) => {
        e.preventDefault();
        setOver(true);
      }}
      onDragLeave={() => setOver(false)}
      onDrop={(e) => {
        e.preventDefault();
        setOver(false);
        if (!disabled) take(e.dataTransfer.files);
      }}
      onPaste={(e) => take(e.clipboardData.files)}
      className={`flex cursor-pointer flex-col items-center justify-center gap-1.5 rounded-md border border-dashed text-center transition-colors focus-visible:border-ink ${
        over ? "border-ink bg-sunken" : "border-line-strong hover:border-ink"
      } ${compact ? "px-4 py-5" : "px-6 py-10"}`}
    >
      <Icon name="upload" size={compact ? 18 : 22} className="text-ink-3" />
      <p className="text-sm font-medium text-ink">{over ? "Drop to upload" : "Drop images here or click to choose"}</p>
      <p className="text-xs text-ink-3">JPEG, PNG, WebP, AVIF, GIF or HEIC up to 12 MB · converted to WebP, max 1600px</p>
      <input
        ref={input}
        type="file"
        accept={ACCEPT}
        multiple
        hidden
        onChange={(e) => {
          take(e.target.files);
          e.target.value = "";
        }}
      />
    </div>
  );
}

export function UploadQueue({ jobs, onDismiss }: { jobs: UploadJob[]; onDismiss: (key: string) => void }) {
  if (!jobs.length) return null;
  return (
    <ul className="divide-y divide-line st-card" aria-live="polite">
      {jobs.map((j) => (
        <li key={j.key} className="flex items-center gap-3 px-3 py-2 text-sm">
          <Icon name={j.status === "error" ? "warning" : j.status === "done" ? "check" : "upload"} size={14} className={j.status === "error" ? "text-danger" : j.status === "done" ? "text-accent" : "text-ink-3"} />
          <span className="min-w-0 flex-1">
            <span className="block truncate text-ink">{j.name}</span>
            {j.status === "uploading" ? (
              <span className="mt-1 block h-0.5 w-full bg-line">
                <span className="block h-full bg-ink transition-[width]" style={{ width: `${Math.round(j.progress * 100)}%` }} />
              </span>
            ) : (
              <span className={`block text-xs ${j.status === "error" ? "text-danger" : "text-ink-3"}`}>
                {j.status === "error" ? j.error : `Uploaded · ${j.item ? `${j.item.width}×${j.item.height} · ${fmtBytes(j.item.size)}` : ""}`}
              </span>
            )}
          </span>
          <span className="tnum shrink-0 text-xs text-ink-3">{j.status === "uploading" ? `${Math.round(j.progress * 100)}%` : fmtBytes(j.size)}</span>
          {j.status !== "uploading" && (
            <button type="button" aria-label="Dismiss" onClick={() => onDismiss(j.key)} className="grid size-7 place-items-center rounded-sm text-ink-3 hover:bg-sunken hover:text-ink">
              <Icon name="close" size={13} />
            </button>
          )}
        </li>
      ))}
    </ul>
  );
}

/** One library tile: thumbnail on the sunken stage, then name and figures. */
export function MediaTile({ item, selected, children, onSelect }: { item: MediaItem; selected?: boolean; children?: ReactNode; onSelect?: () => void }) {
  const thumb = (
    <span className="relative block aspect-square overflow-hidden rounded-sm bg-sunken">
      <img src={item.url} alt={item.alt} loading="lazy" decoding="async" width={item.width} height={item.height} className="absolute inset-0 size-full object-contain" />
      {selected && (
        <span className="absolute right-1.5 top-1.5 grid size-6 place-items-center rounded-sm bg-ink text-bg">
          <Icon name="check" size={14} />
        </span>
      )}
    </span>
  );
  return (
    <div className={`flex flex-col rounded-md border bg-raised p-1.5 transition-colors ${selected ? "border-ink" : "border-line"} ${onSelect ? "hover:border-ink" : ""}`}>
      {onSelect ? (
        <button type="button" onClick={onSelect} aria-pressed={selected} className="text-left" title={item.filename}>
          {thumb}
          <Meta item={item} />
        </button>
      ) : (
        <>
          <a href={item.url} target="_blank" rel="noopener" title="Open full size">
            {thumb}
          </a>
          <Meta item={item} />
        </>
      )}
      {children}
    </div>
  );
}

function Meta({ item }: { item: MediaItem }) {
  return (
    <span className="block px-1 pb-0.5 pt-2">
      <span className="block truncate text-xs font-medium text-ink" title={item.filename}>
        {item.filename}
      </span>
      <span className="tnum mt-0.5 block truncate text-[0.6875rem] text-ink-3">
        {item.width}×{item.height} · {fmtBytes(item.size)} · {fmtDate(item.createdAt)}
      </span>
    </span>
  );
}
