import type { APIRoute } from "astro";
import { fullBackup } from "@cms/studio/backup.server";
import { promoteDue } from "@cms/studio/maintenance.server";
import { safeEqual } from "@cms/studio/auth";
import { fail, json } from "@cms/studio/route";

export const prerender = false;

/**
 * Optional (a Coolify scheduled task, if wanted): full CMS backup now, and promote scheduled articles
 * that are due to `published` with an IndexNow ping. The app already does both on its own
 * (src/cms/studio/maintenance.server.ts); this endpoint forces it.
 * Requires `Authorization: Bearer $CRON_SECRET`; refuses to run if CRON_SECRET is unset.
 */
export const GET: APIRoute = async ({ request }) => {
  const secret = process.env["CRON_SECRET"];
  if (!secret || !safeEqual(request.headers.get("authorization") ?? "", `Bearer ${secret}`)) return fail("Unauthorized", 401);
  const published = await promoteDue();
  const backup = await fullBackup("scheduled");
  return json({ ok: true, published, backup, ts: new Date().toISOString() });
};
