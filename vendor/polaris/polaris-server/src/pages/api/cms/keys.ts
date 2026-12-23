import { cmsAction, fail, json } from "@cms/studio/route";
import { createApiKey, listApiKeys, revokeApiKey } from "@cms/studio/api-keys";

export const prerender = false;

/** API keys: list · create · revoke. Session only: a key can never mint or revoke keys. */
export const POST = cmsAction(
  async (_ctx, body) => {
    if (body.action === "list") return json({ keys: await listApiKeys() });
    if (body.action === "create") {
      const { raw, record } = await createApiKey(String(body.name ?? "Untitled"), body.scope === "read" ? "read" : "write", Math.min(Math.max(Number(body.days) || 0, 0), 3650));
      return json({ key: raw, record });
    }
    if (body.action === "revoke") {
      await revokeApiKey(Number(body.id));
      return json({ ok: true });
    }
    return fail("Unknown action");
  },
  { session: true },
);
