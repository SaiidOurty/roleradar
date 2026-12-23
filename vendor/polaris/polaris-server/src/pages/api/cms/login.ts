import type { APIRoute } from "astro";
import { beginLogin, checkCredentials, loginSucceeded, sameOrigin, startSession, studioConfigured } from "@cms/studio/auth";
import { fail, json, limitBody } from "@cms/studio/route";

export const prerender = false;

export const POST: APIRoute = async ({ request, cookies }) => {
  if (!sameOrigin(request)) return fail("Forbidden origin", 403);
  if (!studioConfigured()) return fail("Studio is not configured: set ADMIN_USERNAME and ADMIN_PASSWORD.", 503);
  let body: { username?: unknown; password?: unknown } | null;
  try {
    body = (await limitBody(request, 4096).json()) as typeof body;
  } catch {
    return fail("Invalid request");
  }
  try {
    const attempt = await beginLogin(request);
    if (attempt === null) return fail("Too many attempts. Try again later.", 429);
    if (!checkCredentials(String(body?.username ?? ""), String(body?.password ?? ""))) return fail("Invalid username or password", 401);
    await startSession(request, cookies);
    await loginSucceeded(attempt);
    return json({ ok: true });
  } catch {
    console.error("[polaris] Sign-in failed; inspect database availability and migrations.");
    return fail("Sign-in is not available right now. Try again in a minute.", 503);
  }
};
