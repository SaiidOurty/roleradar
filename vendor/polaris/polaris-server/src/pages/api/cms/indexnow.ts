import { cmsAction, fail, json } from "@cms/studio/route";
import { indexNowKey, normaliseUrls, submitIndexNow } from "@cms/studio/indexing.server";

export const prerender = false;

/** Submit URLs to IndexNow (Bing, Yandex, Seznam, Naver…). Body { urls: string[] } (paths or absolute). */
export const POST = cmsAction(async (_ctx, body) => {
  if (!Array.isArray(body.urls) || !body.urls.length) return fail("urls array is required");
  const urls = normaliseUrls(body.urls).slice(0, 10_000);
  if (!urls.length) return fail("No valid URLs for this host");
  if (!indexNowKey()) return fail("INDEXNOW_KEY is not set", 500);
  const r = await submitIndexNow(urls);
  return json({ ...r, submitted: urls.length, urls });
});
