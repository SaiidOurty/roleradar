import { cmsAction, fail, json } from "@cms/studio/route";
import { deleteMedia, listMedia } from "@cms/studio/media.server";

export const prerender = false;

/** Media library: list · delete */
export const POST = cmsAction(async (_ctx, body) => {
  if (body.action === "list") return json({ media: await listMedia() });
  if (body.action === "delete") {
    await deleteMedia(String(body.id));
    return json({ ok: true });
  }
  return fail("Unknown action");
}, { readActions: ["list"] });
