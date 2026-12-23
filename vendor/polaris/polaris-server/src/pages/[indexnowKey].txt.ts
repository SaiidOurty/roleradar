import type { APIRoute } from "astro";
import { indexNowKey } from "@cms/studio/indexing.server";

export const prerender = false;

/** /<INDEXNOW_KEY>.txt, so search engines can verify the IndexNow key. Anything else is a 404. */
export const GET: APIRoute = async ({ params }) => {
  const key = indexNowKey();
  if (!key || params["indexnowKey"] !== key) return new Response("Not found", { status: 404 });
  return new Response(key, { headers: { "Content-Type": "text/plain; charset=utf-8", "Cache-Control": "public, max-age=86400" } });
};
