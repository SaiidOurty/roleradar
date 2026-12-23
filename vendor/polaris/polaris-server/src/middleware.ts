// 1. The admin gate: every /studio address shows the sign-in form in place until the admin is signed in.
// 2. The read API (/api/content) asks for POLARIS_CONTENT_KEY when one is set.
import { defineMiddleware } from "astro:middleware";
import { getSession, safeEqual } from "@cms/studio/auth";
import { studioHeaders } from "@cms/studio/headers";
import { maintenanceTick } from "@cms/studio/maintenance.server";
import { fail } from "@cms/studio/route";

const LOGIN = "/studio/login";

export const onRequest = defineMiddleware(async (ctx, next) => {
  const path = ctx.url.pathname;
  maintenanceTick();

  if (path === "/studio/theme.css") return next();
  if (path === "/studio" || path.startsWith("/studio/")) {
    let res: Response;
    const signedIn = Boolean(await getSession(ctx.cookies));
    (ctx.locals as { studio?: boolean }).studio = signedIn;
    if (path === LOGIN) res = signedIn ? ctx.redirect("/studio", 302) : await next();
    else res = signedIn ? await next() : await ctx.rewrite(LOGIN);
    studioHeaders(res.headers);
    return res;
  }
  if (path.startsWith("/api/content/")) {
    const key = process.env["POLARIS_CONTENT_KEY"];
    if (key && !safeEqual(ctx.request.headers.get("x-polaris-key") ?? "", key)) return fail("Send the content key in X-Polaris-Key", 401);
  }
  return next();
});
