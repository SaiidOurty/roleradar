import { cmsAction, fail, json } from "@cms/studio/route";
import { runSiteAudit, searchReport } from "@cms/studio/seo.server";
import { deleteRedirect, dismissNotFound, listNotFound, listRedirects, saveRedirect } from "@cms/studio/redirects.server";

export const prerender = false;

/** SEO tools: audit · search {fresh} · redirects · add-redirect {from,to,code} · delete-redirect {id} · dismiss-missing {path} */
export const POST = cmsAction(
  async (_ctx, body) => {
    const lists = async () => {
      const [redirects, missing] = await Promise.all([listRedirects(), listNotFound()]);
      return json({ redirects, missing });
    };
    switch (body.action) {
      case "audit":
        return json(await runSiteAudit());
      case "search":
        return json(await searchReport(body.fresh === true));
      case "redirects":
        return lists();
      case "add-redirect":
        await saveRedirect({ from: String(body.from ?? ""), to: String(body.to ?? ""), code: Number(body.code) || 301 });
        return lists();
      case "delete-redirect":
        if (!Number.isInteger(Number(body.id))) return fail("id is required");
        await deleteRedirect(Number(body.id));
        return lists();
      case "dismiss-missing":
        await dismissNotFound(String(body.path ?? ""));
        return lists();
      default:
        return fail("Unknown action");
    }
  },
  { readActions: ["audit", "search", "redirects"] },
);
