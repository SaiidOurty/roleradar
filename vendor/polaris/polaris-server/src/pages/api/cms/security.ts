import { getSession, listLogins, listSessions, revokeOtherSessions, revokeSession } from "@cms/studio/auth";
import { cmsAction, fail, json } from "@cms/studio/route";

export const prerender = false;

/** Admin sessions and the sign-in log: list · revoke {id} · revoke-others. Session only. */
export const POST = cmsAction(
  async (ctx, body) => {
    const me = await getSession(ctx.cookies);
    if (!me) return fail("Unauthorized", 401);
    if (body.action === "revoke") {
      const id = Number(body.id);
      if (!Number.isInteger(id)) return fail("id is required");
      await revokeSession(id);
    } else if (body.action === "revoke-others") await revokeOtherSessions(me.id);
    else if (body.action !== "list") return fail("Unknown action");
    const [sessions, logins] = await Promise.all([listSessions(me.id), listLogins()]);
    return json({ sessions, logins });
  },
  { session: true },
);
