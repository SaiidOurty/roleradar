// What a post can link to besides other posts: the pages listed in polaris.config.json and the blog's own listings.
import { settings } from "./settings";
import { CATEGORIES, categoryHref, categoryLabel, journalPath, type BlogLang } from "./journal/config";
import type { LinkTarget } from "./journal/internal-links";

export function siteTargets(lang: BlogLang | "all" = "all"): LinkTarget[] {
  return settings.languages
    .filter((l) => lang === "all" || l.code === lang)
    .flatMap((l) => [
      ...settings.pages.filter((p) => p.lang === l.code).map((p): LinkTarget => ({ title: p.title, url: p.url, type: "Hub", keywords: p.keywords, meta: "Page" })),
      { title: "Blog", url: journalPath(l.code), type: "Tool", keywords: [], meta: l.code.toUpperCase() } as LinkTarget,
      ...CATEGORIES.map((c): LinkTarget => ({ title: categoryLabel(c.key, l.code), url: categoryHref(c.key, l.code), type: "Tool", keywords: [], meta: `Blog category · ${l.code.toUpperCase()}` })),
    ]);
}

/** Every public static URL (for IndexNow and the Search Console checker). */
export function siteUrls(): Array<{ url: string; type: "Page" | "Category"; title: string }> {
  return siteTargets("all").map((t) => ({ url: t.url, type: t.meta === "Page" ? "Page" : "Category", title: `${t.title} (${t.meta ?? ""})` }));
}
