import type { Article } from "./types";
import { isLive } from "./types";
import { slugify } from "./config";
import { extractLinks, normalizeUrl } from "./link-audit";

/**
 * SEO advice (pure, client-safe). `adviseArticle` looks at one text; `auditSite` looks at how the whole
 * blog fits together. The 11-check score in seo.ts stays the pass mark; this says what to improve next.
 */
export type Severity = "high" | "medium" | "low";
export interface Advice {
  id: string;
  severity: Severity;
  title: string;
  fix: string;
}

type Text = Pick<Article, "title" | "content" | "focusKeyword"> & { seoTitle?: string | undefined; summary?: string[] | undefined; host?: string | undefined };

const words = (s: string) => s.trim().split(/\s+/).filter(Boolean).length;
const VAGUE = /^(here|click here|read more|more|this|this page|link|see here|tutaj|hier|więcej|mehr)$/i;
/** Prose only: code, tables, lists, headings, quotes and images are not paragraphs. */
const isProse = (b: string) => !/^\s*(#|```|\||[-*+]\s|\d+[.)]\s|>|!\[|:::)/.test(b);

export function adviseArticle(a: Text): Advice[] {
  const out: Advice[] = [];
  const add = (id: string, severity: Severity, title: string, fix: string) => out.push({ id, severity, title, fix });
  const text = a.content.replace(/```[\s\S]*?```/g, "");
  if (!text.trim()) return out;
  const blocks = text.split(/\n\s*\n/).filter((b) => b.trim());
  const heads = [...text.matchAll(/^(#{1,6})\s+(.+)$/gm)].map((m) => ({ level: m[1]!.length, text: m[2]!.trim() }));
  const h2 = heads.filter((h) => h.level === 2);
  const links = extractLinks(text, a.host);
  const total = words(text);

  if (heads.some((h) => h.level === 1)) add("h1-in-body", "high", "There is a # heading in the text", "The article title is already the main heading. Use ## for sections.");
  const skip = heads.find((h, i) => h.level > (heads[i - 1]?.level ?? 1) + 1);
  if (skip) add("heading-skip", "medium", `Heading level jumps at "${skip.text.slice(0, 60)}"`, "Go down one level at a time: ## for a section, then ### inside it.");
  const seen = new Set<string>();
  const dupHead = heads.find((h) => seen.has(slugify(h.text)) || !seen.add(slugify(h.text)));
  if (dupHead) add("heading-dup", "low", `The heading "${dupHead.text.slice(0, 60)}" appears twice`, "Give each section its own heading so readers and search engines can tell them apart.");
  if (total > 400 && h2.length < 2) add("few-headings", "medium", "The text has almost no section headings", "Add a ## heading for each question the article answers.");

  // Answer first: the paragraph right after an H2 should answer it quickly.
  const slow = blocks.flatMap((b, i) => (/^##\s/.test(b.trim()) ? [{ head: b.trim().split("\n")[0]!.slice(3), next: b.trim().includes("\n") ? b.trim().split("\n").slice(1).join("\n") : (blocks[i + 1] ?? "") }] : [])).filter((s) => isProse(s.next) && words(s.next) > 70);
  if (slow.length) add("answer-first", "medium", `${slow.length} section${slow.length > 1 ? "s open" : " opens"} with a long paragraph`, `Open with a direct answer of 40 to 60 words, then explain. Start with "${slow[0]!.head.slice(0, 60)}".`);
  const long = blocks.filter((b) => isProse(b) && words(b) > 110).length;
  if (long) add("long-paragraphs", "low", `${long} paragraph${long > 1 ? "s are" : " is"} longer than 110 words`, "Split them. Two or three sentences each is easier to read on a phone.");
  if (total > 500 && !/^\s*([-*+]\s|\d+[.)]\s|\|)/m.test(text)) add("no-structure", "low", "No list or table in the text", "Turn steps, options or numbers into a list or a table. They are easier to scan and to quote.");

  if (total > 500 && !links.some((l) => l.type === "external")) add("no-sources", "medium", "No link to an outside source", "Link the official page or study behind your main facts.");
  const vague = links.filter((l) => VAGUE.test(l.anchor));
  if (vague.length) add("vague-anchor", "medium", `${vague.length} link${vague.length > 1 ? "s say" : " says"} "${vague[0]!.anchor}"`, "Use words that describe the page you link to.");
  const internal = links.filter((l) => l.type === "internal").length;
  if (total > 900 && internal < 3) add("few-internal", "medium", `Only ${internal} internal link${internal === 1 ? "" : "s"} in a long article`, "Link at least 3 related pages. Link Genius lists places where the words already fit.");
  const noAlt = [...text.matchAll(/!\[\s*\]\(/g)].length;
  if (noAlt) add("missing-alt", "medium", `${noAlt} image${noAlt > 1 ? "s have" : " has"} no alt text`, "Describe what the picture shows in one short sentence.");
  if (a.focusKeyword && total > 100) {
    const n = text.toLowerCase().split(a.focusKeyword.toLowerCase()).length - 1;
    if ((n / total) * 100 > 2.5) add("stuffing", "high", `The focus keyword appears ${n} times`, "Swap some of them for natural variations.");
  }
  if (a.summary && !a.summary.length && total > 600) add("no-summary", "low", "No summary points", "Add 3 or 4 key points. They show at the top and give AI assistants something clean to quote.");
  const t = a.seoTitle || a.title;
  if (t.length > 0 && t.length < 25) add("short-title", "low", "The search title is very short", "Use the space, up to 60 characters, to say what the reader gets.");
  const rank = { high: 0, medium: 1, low: 2 };
  return out.sort((x, y) => rank[x.severity] - rank[y.severity]);
}

/* ── Whole blog ─────────────────────────────────────────────────────── */

export interface SiteIssue extends Advice {
  articles: { id: number; title: string; detail: string }[];
}
export interface SiteAudit {
  /** Share of live articles without a high or medium issue, 0 to 100. */
  health: number;
  live: number;
  issues: SiteIssue[];
}

type AuditArticle = Pick<Article, "id" | "slug" | "title" | "metaDescription" | "focusKeyword" | "content" | "status" | "publishedAt" | "updatedAt" | "isPillar" | "pillarId" | "featuredImage" | "seoScore"> & { noindex?: boolean; seoTitle?: string; lang?: string };

const STALE_DAYS = 365;

export function auditSite(all: AuditArticle[], opts: { host?: string; redirected?: Set<string>; href?: (a: AuditArticle) => string; folders?: string[]; now?: number } = {}): SiteAudit {
  const now = opts.now ?? Date.now();
  const live = all.filter((a) => isLive(a, now));
  const indexed = live.filter((a) => !a.noindex);
  const href = opts.href ?? ((a: AuditArticle) => `/blog/${a.slug}`);
  const inArticles = new RegExp(`^(${(opts.folders ?? ["/blog"]).join("|")})/[a-z0-9-]+$`);
  const pathOf = new Map(all.map((a) => [normalizeUrl(href(a)), a]));
  const issues: SiteIssue[] = [];
  const add = (id: string, severity: Severity, title: string, fix: string, articles: SiteIssue["articles"]) => {
    if (articles.length) issues.push({ id, severity, title, fix, articles });
  };
  const item = (a: AuditArticle, detail: string) => ({ id: a.id, title: a.title, detail });
  /** Articles that share a value (within one language), each told who the others are. */
  const shared = (value: (a: AuditArticle) => string) => {
    const groups = new Map<string, AuditArticle[]>();
    for (const a of indexed) {
      const v = value(a).trim().toLowerCase();
      if (v) groups.set(`${a.lang ?? ""}|${v}`, [...(groups.get(`${a.lang ?? ""}|${v}`) ?? []), a]);
    }
    return [...groups.values()].filter((g) => g.length > 1).flatMap((g) => g.map((a) => item(a, `Same as: ${g.filter((x) => x !== a).map((x) => x.title).join(", ")}`)));
  };

  // Links between articles.
  const inbound = new Map<number, number>();
  const broken: SiteIssue["articles"] = [];
  const early: SiteIssue["articles"] = [];
  const hops: SiteIssue["articles"] = [];
  for (const a of live) {
    const targets = new Set(extractLinks(a.content, opts.host).filter((l) => l.type === "internal").map((l) => normalizeUrl(l.url, opts.host)));
    for (const path of targets) {
      const to = pathOf.get(path);
      if (to && to !== a) {
        if (isLive(to, now)) inbound.set(to.id, (inbound.get(to.id) ?? 0) + 1);
        else early.push(item(a, `Links to "${to.title}", which is not published yet`));
      } else if (opts.redirected?.has(path)) hops.push(item(a, `Links to ${path}, which redirects`));
      else if (!to && inArticles.test(path)) broken.push(item(a, `Links to ${path}, which does not exist`));
    }
  }
  add("broken-links", "high", "Links to articles that do not exist", "Fix the address or remove the link.", broken);
  add("same-keyword", "high", "Articles compete for the same keyword", "Keep the stronger one. Merge the other into it and redirect, or give it a different focus keyword.", shared((a) => a.focusKeyword));
  add("same-title", "high", "Articles share the same search title", "Write a different title for each page.", shared((a) => a.seoTitle || a.title));
  add("same-description", "medium", "Articles share the same meta description", "Write a different description for each page.", shared((a) => a.metaDescription));
  add("orphans", "medium", "No other article links here", "Add a link from two or three related articles, the pillar first.", indexed.length > 1 ? indexed.filter((a) => !inbound.get(a.id)).map((a) => item(a, "0 internal links from other articles")) : []);
  add("low-score", "medium", "SEO score below 80", "Open the article and work through the checklist in the SEO panel.", indexed.filter((a) => a.seoScore < 80).sort((x, y) => x.seoScore - y.seoScore).map((a) => item(a, `Score ${a.seoScore}`)));
  add("no-keyword", "medium", "No focus keyword", "Pick the one phrase this article should be found for.", indexed.filter((a) => !a.focusKeyword.trim()).map((a) => item(a, "Focus keyword is empty")));
  add("cluster-unlinked", "medium", "Supporting article does not link to its pillar", "Link the pillar near the top of the article.", indexed.flatMap((a) => {
    const pillar = a.pillarId ? all.find((p) => p.id === a.pillarId) : undefined;
    if (!pillar || !isLive(pillar, now)) return [];
    const linked = extractLinks(a.content, opts.host).some((l) => normalizeUrl(l.url, opts.host) === normalizeUrl(href(pillar)));
    return linked ? [] : [item(a, `Pillar: ${pillar.title}`)];
  }));
  add("early-links", "low", "Links to articles that are not live yet", "Nothing to do if the target is scheduled soon. Otherwise publish it or remove the link.", early);
  add("redirect-links", "low", "Links that go through a redirect", "Point the link at the final address.", hops);
  add("no-image", "low", "No featured image", "Add one. It shows on cards and when the page is shared.", indexed.filter((a) => !a.featuredImage).map((a) => item(a, "Featured image is empty")));
  add("stale", "low", "Not updated for a year", "Check the facts, refresh what changed and save.", indexed.filter((a) => now - Date.parse(a.updatedAt) > STALE_DAYS * 86_400_000).map((a) => item(a, `Last updated ${a.updatedAt.slice(0, 10)}`)));

  const flagged = new Set(issues.filter((i) => i.severity !== "low").flatMap((i) => i.articles.map((a) => a.id)));
  return { health: live.length ? Math.round((live.filter((a) => !flagged.has(a.id)).length / live.length) * 100) : 100, live: live.length, issues };
}
