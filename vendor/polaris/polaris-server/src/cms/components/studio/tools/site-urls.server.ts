import { site } from "@cms/site";
import { getLiveArticles } from "@cms/journal/articles.server";
import { articleHref } from "@cms/journal/config";
import { siteUrls } from "@cms/site-links";

export type SiteUrlType = "Page" | "Category" | "Article" | "Hub" | "Stitch" | "Tool";

export interface SiteUrl {
  path: string;
  url: string;
  type: SiteUrlType;
  label: string;
}

/**
 * Every public URL worth indexing, in every language: the static pages, blog indexes
 * and categories, and live articles. Used by the Indexing checker and the IndexNow manager.
 */
export async function getSiteUrls(): Promise<SiteUrl[]> {
  const live = await getLiveArticles("all").catch(() => []);
  const entry = (path: string, type: SiteUrlType, label: string): SiteUrl => ({ path, url: `${site.url}${path}`, type, label });
  return [...siteUrls().map((u) => entry(u.url, u.type, u.title)), ...live.map((a) => entry(articleHref(a.slug, a.lang), "Article", `${a.title} (${a.lang.toUpperCase()})`))];
}
