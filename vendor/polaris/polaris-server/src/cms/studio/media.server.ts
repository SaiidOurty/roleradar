import sharp from "sharp";
import { desc, eq, inArray, sql } from "drizzle-orm";
import { getDb } from "@cms/db/client";
import { media } from "@cms/db/schema";
import { slugify } from "@cms/journal/config";

/**
 * Uploads are converted to WebP (max 1600px, quality 80, like Polaris) and stored in Postgres, so the
 * site needs no storage bucket. Served from /media/<id>/<name>.webp with an immutable cache header.
 * SVG figures (charts exported from a spreadsheet, diagrams) are rasterised at 2x and stored as
 * lossless WebP: an uploaded SVG is never served as SVG, so it can't carry script onto our origin.
 */
export const MAX_UPLOAD_BYTES = 12 * 1024 * 1024;
/** A small file can unpack into a huge picture; 100 MP is past any camera we use. */
const MAX_PIXELS = 100_000_000;
const ALLOWED = /^image\/(jpeg|png|webp|avif|gif|svg\+xml|heic|heif|tiff)$/;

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

export const mediaUrl = (id: string, filename: string) => `/media/${id}/${filename}`;

export class UploadError extends Error {}

export async function storeUpload(file: File, alt = "", source = "") {
  if (file.size > MAX_UPLOAD_BYTES) throw new UploadError("Image is over 12 MB");
  // A declared non-image type is refused; a missing or generic type (curl sends
  // application/octet-stream) is decided by what sharp can actually decode.
  const generic = !file.type || file.type === "application/octet-stream";
  if (!generic && !ALLOWED.test(file.type)) throw new UploadError("Only image files can be uploaded");
  const buf = Buffer.from(await file.arrayBuffer());
  const fmt = await sharp(buf, { limitInputPixels: MAX_PIXELS }).metadata().then((m) => m.format ?? "", () => "");
  if (!/^(jpeg|png|webp|avif|gif|heif|tiff|svg)$/.test(fmt)) throw new UploadError("Only image files can be uploaded");
  const isSvg = fmt === "svg";
  let out: { data: Buffer; info: { width: number; height: number } };
  try {
    out = await sharp(buf, { failOn: "error", limitInputPixels: MAX_PIXELS, ...(isSvg ? { density: 192 } : {}) })
      .rotate()
      .resize(1600, 1600, { fit: "inside", withoutEnlargement: true })
      // Figures keep crisp edges: SVG lossless, PNG (screenshots, exported charts) at a higher quality.
      .webp(isSvg ? { lossless: true } : { quality: fmt === "png" ? 90 : 80 })
      .toBuffer({ resolveWithObject: true });
  } catch {
    throw new UploadError("Could not process image");
  }
  const base = slugify(file.name.replace(/\.[^.]+$/, "")).slice(0, 80) || "image";
  const filename = `${base}.webp`;
  const [row] = await getDb()
    .insert(media)
    .values({ filename, mime: "image/webp", width: out.info.width, height: out.info.height, size: out.data.length, alt: alt.slice(0, 300), source: source.slice(0, 1000), bytes: out.data })
    .returning({ id: media.id, createdAt: media.createdAt });
  if (!row) throw new UploadError("Could not store image");
  return toItem({ id: row.id, filename, width: out.info.width, height: out.info.height, size: out.data.length, alt, createdAt: row.createdAt });
}

const toItem = (r: { id: string; filename: string; width: number; height: number; size: number; alt: string; createdAt: Date }): MediaItem => ({
  ...r,
  url: mediaUrl(r.id, r.filename),
  createdAt: r.createdAt.toISOString(),
});

export async function listMedia(limit = 200) {
  const rows = await getDb()
    .select({ id: media.id, filename: media.filename, width: media.width, height: media.height, size: media.size, alt: media.alt, createdAt: media.createdAt })
    .from(media)
    .orderBy(desc(media.createdAt))
    .limit(limit);
  return rows.map(toItem);
}

export type MediaSizes = Record<string, { width: number; height: number }>;
const MEDIA_ID = /\/media\/([0-9a-f-]{36})\//gi;

/** Stored pixel sizes of every uploaded image a piece of Markdown uses, keyed by media id. */
export async function getMediaSizes(markdown: string): Promise<MediaSizes> {
  const ids = [...new Set([...markdown.matchAll(MEDIA_ID)].map((m) => m[1]!.toLowerCase()))];
  if (!ids.length) return {};
  const rows = await getDb().select({ id: media.id, width: media.width, height: media.height }).from(media).where(inArray(media.id, ids));
  return Object.fromEntries(rows.map((r) => [r.id, { width: r.width, height: r.height }]));
}

export async function getMediaBytes(id: string) {
  if (!/^[0-9a-f-]{36}$/i.test(id)) return null;
  const [row] = await getDb().select({ bytes: media.bytes, mime: media.mime }).from(media).where(eq(media.id, id)).limit(1);
  return row ?? null;
}

export async function deleteMedia(id: string) {
  await getDb().delete(media).where(eq(media.id, id));
}

export async function mediaStats() {
  const [r] = await getDb().select({ n: sql<number>`count(*)`.mapWith(Number), bytes: sql<number>`coalesce(sum(size),0)`.mapWith(Number) }).from(media);
  return r;
}
