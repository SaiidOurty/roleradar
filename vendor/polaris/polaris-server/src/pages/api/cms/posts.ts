import { cmsAction, fail, json } from "@cms/studio/route";
import { getAllArticlesAdmin, getArticleByIdAdmin, getLiveArticles, type LangFilter } from "@cms/journal/articles.server";
import { deleteArticle, recomputeScores, saveArticle, setArticleStatus } from "@cms/journal/articles.write.server";
import { articleHref, isBlogLang } from "@cms/journal/config";
import { site } from "@cms/site";
import type { ArticleInput, ArticleStatus } from "@cms/journal/types";

export const prerender = false;

/**
 * Polaris-compatible article API. Auth: Studio session cookie or `Authorization: Bearer sc_…`.
 * Actions: list · list-all · get · save · set-status · delete · recompute-scores.
 * Posts carry `lang` (a code from polaris.config.json, default: the first one) and `translationKey`; `list`
 * and `list-all` take an optional `lang` filter; `save` accepts `translationOf: <id>` to pair a post
 * with its translation.
 */
export const POST = cmsAction(async (_ctx, body) => {
  const lang: LangFilter = isBlogLang(body["lang"]) ? body["lang"] : "all";
  switch (body["action"]) {
    case "list": {
      // Published articles as internal-link targets (for agents).
      const live = await getLiveArticles(lang);
      return json({
        posts: live.map((a) => ({
          id: a.id,
          lang: a.lang,
          title: a.title,
          slug: a.slug,
          url: articleHref(a.slug, a.lang),
          absoluteUrl: `${site.url}${articleHref(a.slug, a.lang)}`,
          category: a.category,
          translationKey: a.translationKey,
          isPillar: a.isPillar,
          intent: a.intent,
          focusKeyword: a.focusKeyword,
          publishedAt: a.publishedAt,
        })),
      });
    }
    case "list-all": {
      const all = (await getAllArticlesAdmin()).filter((a) => lang === "all" || a.lang === lang);
      return json({ posts: all.map(({ content: _c, ...rest }) => (void _c, { ...rest, url: articleHref(rest.slug, rest.lang) })) });
    }
    case "get": {
      const a = await getArticleByIdAdmin(Number(body["id"]));
      return a ? json({ post: { ...a, url: articleHref(a.slug, a.lang) } }) : fail("Article not found", 404);
    }
    case "save": {
      if (!body["post"] || typeof body["post"] !== "object") return fail("post is required");
      const a = await saveArticle(body["post"] as ArticleInput);
      return json({ ok: true, id: a.id, lang: a.lang, slug: a.slug, status: a.status, translationKey: a.translationKey, url: articleHref(a.slug, a.lang), absoluteUrl: `${site.url}${articleHref(a.slug, a.lang)}`, seoScore: a.seoScore });
    }
    case "set-status": {
      const status = String(body["status"]) as ArticleStatus;
      if (!["draft", "scheduled", "published"].includes(status)) return fail("status must be draft, scheduled or published");
      await setArticleStatus(Number(body["id"]), status, (body["publishedAt"] as string | undefined) ?? null);
      return json({ ok: true });
    }
    case "delete":
      await deleteArticle(Number(body["id"]));
      return json({ ok: true });
    case "recompute-scores":
      return json({ updated: await recomputeScores() });
    default:
      return fail("Unknown action");
  }
}, { readActions: ["list", "list-all", "get"] });
