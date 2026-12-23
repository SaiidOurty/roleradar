import type { APIRoute } from "astro";
import { sql } from "drizzle-orm";
import { getDb } from "@cms/db/client";
import { json } from "@cms/studio/route";

/** 200 when the server and its database both answer. */
export const GET: APIRoute = async () => {
  try {
    await getDb().execute(sql`select 1`);
    return json({ ok: true });
  } catch {
    return json({ ok: false, error: "The database does not answer" }, 503);
  }
};
