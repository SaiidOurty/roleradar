/**
 * Pillar → cluster graph (pure), as in Polaris. A non-pillar article joins a pillar when, in order:
 * 1. it names the pillar in "Belongs to pillar" (and is flagged if it doesn't actually link to it),
 * 2. it links to the pillar (may join several),
 * 3. it scores > 9 against a pillar: +10 same primary category, +2 per shared tag, +1 each way when one's
 *    focus keyword appears in the other's title.
 * Otherwise it is unclustered. Clusters list unlinked articles first, then lowest SEO score.
 */
import { articleHref } from "./config";
import { extractLinks, normalizeUrl } from "./link-audit";
import type { Article } from "./types";

type Node = Pick<Article, "id" | "lang" | "title" | "slug" | "category" | "seoScore" | "intent" | "status" | "tags" | "focusKeyword" | "content" | "isPillar" | "pillarId">;

export interface ClusterNode {
  id: number;
  lang: Article["lang"];
  title: string;
  slug: string;
  category: string;
  seoScore: number;
  status: Article["status"];
  linksToPillar: boolean;
  /** How it joined: chosen in the editor, by linking, or by topic score. */
  via: "manual" | "link" | "score" | null;
}

export interface PillarNode extends Omit<ClusterNode, "linksToPillar" | "via"> {
  clusters: ClusterNode[];
}

export interface ContentGraph {
  pillars: PillarNode[];
  unclustered: ClusterNode[];
}

function linksTo(p: Node, pillar: Pick<Node, "slug" | "lang">, host?: string) {
  const target = normalizeUrl(articleHref(pillar.slug, pillar.lang));
  return extractLinks(p.content, host).some((l) => l.type === "internal" && normalizeUrl(l.url, host) === target);
}

function matchScore(post: Node, pillar: Node) {
  let s = post.category === pillar.category ? 10 : 0;
  const tags = new Set(pillar.tags.map((t) => t.toLowerCase()));
  for (const t of post.tags) if (tags.has(t.toLowerCase())) s += 2;
  if (pillar.focusKeyword && post.title.toLowerCase().includes(pillar.focusKeyword.toLowerCase())) s += 1;
  if (post.focusKeyword && pillar.title.toLowerCase().includes(post.focusKeyword.toLowerCase())) s += 1;
  return s;
}

const base = (n: Node) => ({ id: n.id, lang: n.lang, title: n.title, slug: n.slug, category: n.category, seoScore: n.seoScore, status: n.status });

export function buildContentGraph(all: Node[], host?: string): ContentGraph {
  const pillars: PillarNode[] = all.filter((p) => p.isPillar).map((p) => ({ ...base(p), clusters: [] }));
  const pillarSrc = new Map(all.filter((p) => p.isPillar).map((p) => [p.id, p]));
  const unclustered: ClusterNode[] = [];

  for (const post of all.filter((p) => !p.isPillar)) {
    const manual = post.pillarId != null ? pillars.find((p) => p.id === post.pillarId) : undefined;
    if (manual) {
      manual.clusters.push({ ...base(post), linksToPillar: linksTo(post, manual, host), via: "manual" });
      continue;
    }
    const linked = pillars.filter((p) => linksTo(post, p, host));
    if (linked.length) {
      for (const p of linked) p.clusters.push({ ...base(post), linksToPillar: true, via: "link" });
      continue;
    }
    let best: PillarNode | null = null;
    let bestScore = 9;
    for (const p of pillars) {
      if (p.lang !== post.lang) continue;
      const s = matchScore(post, pillarSrc.get(p.id)!);
      if (s > bestScore) {
        best = p;
        bestScore = s;
      }
    }
    if (best) best.clusters.push({ ...base(post), linksToPillar: false, via: "score" });
    else unclustered.push({ ...base(post), linksToPillar: false, via: null });
  }

  for (const p of pillars) p.clusters.sort((a, b) => Number(a.linksToPillar) - Number(b.linksToPillar) || a.seoScore - b.seoScore);
  return { pillars, unclustered };
}
