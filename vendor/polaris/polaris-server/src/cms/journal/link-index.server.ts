import { siteTargets } from "@cms/site-links";
import { articleHref, categoryLabel, type BlogLang } from "./config";
import type { Article } from "./types";
import type { LinkTarget } from "./internal-links";

/**
 * Everything a post can link to: other posts, then the site's own pages (static pages,
 * blog listings). With `lang`, only targets in that language (a Polish post links Polish pages).
 * Longer, more specific titles first.
 */
export async function buildLinkIndex(articleList: Pick<Article, "title" | "slug" | "lang" | "tags" | "focusKeyword" | "isPillar" | "category">[], lang?: BlogLang) {
  const index: LinkTarget[] = articleList
    .filter((a) => !lang || a.lang === lang)
    .map((a) => ({
      title: a.title,
      url: articleHref(a.slug, a.lang),
      type: "Article" as const,
      keywords: [...a.tags, a.focusKeyword].filter((k) => k && k.length > 4),
      isPillar: a.isPillar,
      meta: `${categoryLabel(a.category, a.lang)} · ${a.lang.toUpperCase()}`,
    }));
  return [...index, ...siteTargets(lang ?? "all").sort((a, b) => b.title.length - a.title.length)];
}
