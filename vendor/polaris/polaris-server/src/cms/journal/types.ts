import type { BlogLang, Intent } from "./config";

export type ArticleStatus = "draft" | "scheduled" | "published";

/** An article as the app sees it (dates as ISO strings so it crosses the server/client boundary). */
export interface Article {
  id: number;
  lang: BlogLang;
  slug: string;
  /** Shared with the post's translation in the other language; "" when there is none. */
  translationKey: string;
  title: string;
  excerpt: string;
  metaDescription: string;
  focusKeyword: string;
  seoTitle: string;
  canonicalUrl: string;
  noindex: boolean;
  category: string;
  categories: string[];
  tags: string[];
  authorName: string;
  authorBio: string;
  content: string;
  featuredImage: string;
  featuredImageAlt: string;
  summary: string[];
  readingTime: number;
  status: ArticleStatus;
  intent: Intent;
  isPillar: boolean;
  isHighlighted: boolean;
  pillarId: number | null;
  seoScore: number;
  publishedAt: string | null;
  createdAt: string;
  updatedAt: string;
}

/** Light shape for lists and cards (no body). */
export type ArticleSummary = Omit<Article, "content" | "authorBio">;

/** Is the article visible to the public right now? */
export function isLive(a: Pick<Article, "status" | "publishedAt">, now = Date.now()) {
  if (a.status === "published") return true;
  return a.status === "scheduled" && !!a.publishedAt && Date.parse(a.publishedAt) <= now;
}

/**
 * Input accepted by the Studio editor and POST /api/cms/posts {action:"save"}.
 * Field names match Polaris so existing agents and scripts keep working; `lang` and
 * `translationKey` are optional (lang defaults to the first language).
 */
export interface ArticleInput {
  id?: number | string;
  lang?: string;
  translationKey?: string;
  /** Convenience for agents: the id of the post this one translates (its key is reused or created). */
  translationOf?: number | string;
  title?: string;
  slug?: string;
  excerpt?: string;
  metaDescription?: string;
  focusKeyword?: string;
  /** These three keep their saved value when left out, so older scripts cannot reset them. */
  seoTitle?: string;
  canonicalUrl?: string;
  noindex?: boolean;
  category?: string;
  categories?: string[];
  tags?: string[];
  authorName?: string;
  authorBio?: string;
  content?: string;
  featuredImage?: string;
  featuredImageAlt?: string;
  summary?: string[];
  status?: ArticleStatus;
  intent?: string;
  isPillar?: boolean;
  isHighlighted?: boolean;
  pillarId?: number | string | null;
  /** ISO time; required for `scheduled`, optional backdate for `published`. */
  publishedAt?: string | null;
}
