import { cmsAction, fail, json } from "@cms/studio/route";
import { gscConfigured, inspectUrl, normaliseUrls } from "@cms/studio/indexing.server";

export const prerender = false;

/** Google Search Console URL Inspection (read-only). Body { url }. */
export const POST = cmsAction(async (_ctx, body) => {
  if (!gscConfigured()) return fail("GOOGLE_SERVICE_ACCOUNT_JSON is not set. See the setup steps on the Indexing page.", 503);
  const [url] = normaliseUrls([body.url]);
  if (!url) return fail("url is required");
  return json(await inspectUrl(url));
});
