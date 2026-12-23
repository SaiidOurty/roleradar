import type { APIRoute } from "astro";
import { endSession, sameOrigin } from "@cms/studio/auth";
import { fail, json } from "@cms/studio/route";

export const prerender = false;

export const POST: APIRoute = async ({ request, cookies }) => {
  if (!sameOrigin(request)) return fail("Forbidden origin", 403);
  try {
    await endSession(cookies);
  } catch {
    return fail("Could not sign out. Try again in a minute.", 503);
  }
  return json({ ok: true });
};
