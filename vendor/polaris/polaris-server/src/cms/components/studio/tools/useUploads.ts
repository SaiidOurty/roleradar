"use client";

import { useCallback, useState } from "react";

export interface MediaItem {
  id: string;
  url: string;
  filename: string;
  width: number;
  height: number;
  size: number;
  alt: string;
  createdAt: string;
}

export interface UploadJob {
  key: string;
  name: string;
  size: number;
  progress: number;
  status: "uploading" | "done" | "error";
  error?: string;
  item?: MediaItem;
}

export const MAX_UPLOAD_BYTES = 12 * 1024 * 1024;
export const ACCEPT = "image/jpeg,image/png,image/webp,image/avif,image/gif,image/svg+xml,image/heic,image/heif,image/tiff";

/** POST one file to /api/cms/upload with progress (fetch has no upload progress, so XHR). */
function uploadOne(file: File, alt: string, onProgress: (p: number) => void) {
  return new Promise<MediaItem>((resolve, reject) => {
    const xhr = new XMLHttpRequest();
    xhr.open("POST", "/api/cms/upload");
    xhr.upload.onprogress = (e) => e.lengthComputable && onProgress(e.loaded / e.total);
    xhr.onload = () => {
      let data: (MediaItem & { error?: string }) | null = null;
      try {
        data = JSON.parse(xhr.responseText);
      } catch {}
      if (xhr.status >= 200 && xhr.status < 300 && data?.id) resolve(data);
      else reject(new Error(data?.error || `Upload failed (${xhr.status})`));
    };
    xhr.onerror = () => reject(new Error("Network error"));
    const fd = new FormData();
    fd.append("file", file);
    if (alt) fd.append("alt", alt);
    xhr.send(fd);
  });
}

/**
 * Upload queue: several files at once, each with its own progress and error. `onDone` fires per
 * finished file so the library can prepend it immediately.
 */
export function useUploads(onDone?: (item: MediaItem) => void) {
  const [jobs, setJobs] = useState<UploadJob[]>([]);

  const patch = (key: string, p: Partial<UploadJob>) => setJobs((js) => js.map((j) => (j.key === key ? { ...j, ...p } : j)));

  const upload = useCallback(
    (files: FileList | File[], alt = "") => {
      const list = Array.from(files);
      const fresh = list.map((f, i) => ({ key: `${Date.now()}-${i}-${f.name}`, name: f.name, size: f.size, progress: 0, status: "uploading" as const, file: f }));
      setJobs((js) => [...fresh.map(({ file: _f, ...j }) => (void _f, j)), ...js]);
      return Promise.all(
        fresh.map(async ({ key, file }) => {
          if (file.size > MAX_UPLOAD_BYTES) return patch(key, { status: "error", error: "Over 12 MB" });
          if (file.type && !file.type.startsWith("image/")) return patch(key, { status: "error", error: "Not an image" });
          try {
            const item = await uploadOne(file, alt, (p) => patch(key, { progress: p }));
            patch(key, { status: "done", progress: 1, item });
            onDone?.(item);
          } catch (e) {
            patch(key, { status: "error", error: e instanceof Error ? e.message : "Upload failed" });
          }
        }),
      );
    },
    [onDone],
  );

  const clearFinished = useCallback(() => setJobs((js) => js.filter((j) => j.status === "uploading")), []);
  const dismiss = useCallback((key: string) => setJobs((js) => js.filter((j) => j.key !== key)), []);

  return { jobs, upload, clearFinished, dismiss };
}
