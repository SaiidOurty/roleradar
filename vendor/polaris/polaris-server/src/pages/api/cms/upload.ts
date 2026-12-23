import type { APIRoute } from "astro";
import { isAuthorizedRequest } from "@cms/studio/auth";
import { MAX_UPLOAD_BYTES, storeUpload, UploadError } from "@cms/studio/media.server";
import { BodyTooLarge, fail, json, limitBody } from "@cms/studio/route";
import { site } from "@cms/site";

export const prerender = false;

/** multipart/form-data with `file` (and optional `alt`) -> WebP stored in Postgres. Returns { url }. */
export const POST: APIRoute = async ({ request, cookies }) => {
  if (!(await isAuthorizedRequest(request, cookies))) return fail("Unauthorized", 401);
  let form: FormData | null = null;
  try {
    form = await limitBody(request, MAX_UPLOAD_BYTES + 64 * 1024).formData();
  } catch (e) {
    if (e instanceof BodyTooLarge) return fail("Image is over 12 MB", 413);
  }
  const file = form?.get("file");
  if (!(file instanceof File)) return fail("No file provided");
  try {
    const item = await storeUpload(file, String(form?.get("alt") ?? ""));
    return json({ ...item, absoluteUrl: `${site.url}${item.url}` });
  } catch (e) {
    if (e instanceof UploadError) return fail(e.message);
    console.error("[upload]", e);
    return fail("Upload failed", 500);
  }
};
