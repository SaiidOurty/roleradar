// The read API for the site in front of this server. GET only, published content only.
//   site · posts?lang&category&tag&page&pageSize · post?lang&slug · resolve?path
//   sitemap.xml · rss.xml?lang · llms.txt · markdown?lang&slug
import type { APIRoute } from "astro";
import { listing, llmsTxt, post, rssXml, siteInfo, sitemapXml } from "@cms/delivery.server";
import { getLiveArticleBySlug } from "@cms/journal/articles.server";
import { DEFAULT_LANG, isBlogLang, isCategory } from "@cms/journal/config";
import { parsePage } from "@cms/journal/public.server";
import { markdownCopy } from "@cms/studio/markdown-copy.server";
import { resolveMissing } from "@cms/studio/redirects.server";
import { fail, json } from "@cms/studio/route";
import { site } from "@cms/site";

const text = (body: string, type: string) => new Response(body, { headers: { "Content-Type": `${type}; charset=utf-8`, "Cache-Control": "public, max-age=600" } });

export const GET: APIRoute = async ({ params, url, request }) => {
  const q = url.searchParams;
  const lang = q.get("lang") || DEFAULT_LANG;
  if (!isBlogLang(lang)) return fail("Unknown language", 404);
  try {
    switch (params["what"]) {
      case "site":
        return json(siteInfo());
      case "posts": {
        const category = q.get("category") || undefined;
        if (category && !isCategory(category)) return fail("Unknown category", 404);
        return json(await listing(lang, { category, tag: q.get("tag") || undefined, page: parsePage(q.get("page")), pageSize: Number(q.get("pageSize")) || undefined }));
      }
      case "post": {
        const found = await post(lang, q.get("slug") ?? "");
        return found ? json(found) : fail("Post not found", 404);
      }
      case "resolve": {
        // The site found nothing at this address: is there a redirect? A miss is noted for the Redirects page.
        const target = new URL(q.get("path") ?? "/", site.url);
        const res = await resolveMissing(new Request(target, { headers: { referer: request.headers.get("x-original-referer") ?? "" } }), target);
        return json(res ? { status: res.status, location: res.headers.get("location") ?? "" } : { status: 404, location: "" });
      }
      case "sitemap.xml":
        return text(await sitemapXml(), "application/xml");
      case "rss.xml":
        return text(await rssXml(lang), "application/rss+xml");
      case "llms.txt":
        return text(await llmsTxt(), "text/plain");
      case "markdown":
        return markdownCopy(await getLiveArticleBySlug(q.get("slug") ?? "", lang));
      default:
        return fail("Unknown request", 404);
    }
  } catch {
    console.error("[polaris] Read API failed; inspect database availability and migrations.");
    return fail("The content is not available right now", 503);
  }
};
