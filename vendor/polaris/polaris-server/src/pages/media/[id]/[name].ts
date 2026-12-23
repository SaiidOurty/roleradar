import type { APIRoute } from "astro";
import sharp from "sharp";
import { getMediaBytes } from "@cms/studio/media.server";
import { MEDIA_WIDTHS } from "@cms/journal/images";

export const prerender = false;

/** Uploaded images. Ids are random and content never changes, so cache forever.
 *  ?w=480|800|1200 returns a smaller WebP; any other width is ignored (the original is served). */
export const GET: APIRoute = async ({ params, url }) => {
  const m = await getMediaBytes(String(params["id"] ?? ""));
  if (!m) return new Response("Not found", { status: 404 });
  let bytes: Uint8Array = new Uint8Array(m.bytes);
  let mime = m.mime;
  const w = Number(url.searchParams.get("w"));
  if (MEDIA_WIDTHS.includes(w) && /^image\/(webp|jpeg|png|avif)$/.test(mime)) {
    try {
      bytes = new Uint8Array(await sharp(bytes).resize({ width: w, withoutEnlargement: true }).webp({ quality: 82 }).toBuffer());
      mime = "image/webp";
    } catch (err) {
      console.error("[media resize]", err);
    }
  }
  return new Response(bytes as BodyInit, {
    headers: { "Content-Type": mime, "Cache-Control": "public, max-age=31536000, immutable", "X-Content-Type-Options": "nosniff" },
  });
};
