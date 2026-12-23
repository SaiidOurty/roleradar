// The admin's colours, worked out from BRAND_COLOR. Public: the sign-in page needs them too.
import type { APIRoute } from "astro";
import { BRAND_COLOR } from "@cms/studio/shell-config";
import { studioThemeCss } from "@cms/studio/theme";

export const prerender = false;
export const GET: APIRoute = () =>
  new Response(studioThemeCss(BRAND_COLOR), { headers: { "Content-Type": "text/css; charset=utf-8", "Cache-Control": "public, max-age=86400", "X-Content-Type-Options": "nosniff" } });
