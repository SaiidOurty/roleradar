/**
 * Link Genius (client-safe). Same idea as Polaris: scan the draft for phrases that name another page
 * and suggest linking them. Improvements over Polaris: whole-word matching, and phrases already inside a
 * link, heading or code span are skipped. Pillar articles are listed first; at most 12 suggestions.
 */

export type LinkTargetType = "Article" | "Hub" | "Stitch" | "Tool";

export interface LinkTarget {
  title: string;
  url: string;
  type: LinkTargetType;
  /** Extra phrases that should also match (tags, focus keyword, alternative names). */
  keywords: string[];
  isPillar?: boolean;
  /** Short context shown under the title (house name, category). */
  meta?: string;
}

export interface LinkSuggestion {
  phrase: string;
  url: string;
  title: string;
  type: LinkTargetType;
  isPillar?: boolean;
  /** Index of the phrase in the content, used by the editor to insert the link in place. */
  index: number;
}

const escapeRe = (s: string) => s.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");

/** Ranges of the text that must not be linked: existing links/images, headings, code. */
function blockedRanges(content: string) {
  const ranges: [number, number][] = [];
  const add = (re: RegExp) => {
    for (const m of content.matchAll(re)) ranges.push([m.index!, m.index! + m[0].length]);
  };
  add(/!?\[[^\]]*\]\([^)]*\)/g);
  add(/^#{1,6}\s.*$/gm);
  add(/`[^`\n]*`/g);
  add(/```[\s\S]*?```/g);
  add(/<[^>]+>/g);
  return ranges;
}

function findPhrase(content: string, phrase: string, blocked: [number, number][]) {
  if (phrase.length < 4) return -1;
  const re = new RegExp(`(?<![\\p{L}\\p{N}])${escapeRe(phrase)}(?![\\p{L}\\p{N}])`, "giu");
  for (const m of content.matchAll(re)) {
    const i = m.index!;
    const end = i + m[0].length;
    if (!blocked.some(([a, b]) => i < b && end > a)) return i;
  }
  return -1;
}

/** URLs already linked in the content (root-relative, or absolute on our own host). */
export function linkedUrls(content: string, host?: string) {
  const out = new Set<string>();
  for (const m of content.matchAll(/\]\(([^)\s]+)/g)) {
    let u = m[1]!;
    if (host) u = u.replace(new RegExp(`^https?://(www\\.)?${escapeRe(host)}`, "i"), "");
    if (u.startsWith("/")) out.add(u.replace(/\/$/, "").toLowerCase());
  }
  return out;
}

export function suggestLinks(content: string, index: LinkTarget[], opts: { host?: string; limit?: number } = {}): LinkSuggestion[] {
  if (!content.trim()) return [];
  const existing = linkedUrls(content, opts.host);
  const blocked = blockedRanges(content);
  const out: LinkSuggestion[] = [];
  for (const t of index) {
    if (existing.has(t.url.replace(/\/$/, "").toLowerCase())) continue;
    const phrases = [t.title, ...t.keywords].filter((p, i, a) => p && a.indexOf(p) === i);
    for (const p of phrases) {
      const i = findPhrase(content, p, blocked);
      if (i >= 0) {
        out.push({ phrase: content.slice(i, i + p.length), url: t.url, title: t.title, type: t.type, ...(t.isPillar ? { isPillar: true } : {}), index: i });
        // a longer phrase claims its words: shorter targets may not suggest a link inside it
        blocked.push([i, i + p.length]);
        break;
      }
    }
  }
  out.sort((a, b) => Number(!!b.isPillar) - Number(!!a.isPillar));
  return out.slice(0, opts.limit ?? 12);
}

/** Replace the phrase at `index` with a markdown link (falls back to the first free occurrence). */
export function insertLink(content: string, s: Pick<LinkSuggestion, "phrase" | "url" | "index">) {
  let i = content.slice(s.index, s.index + s.phrase.length) === s.phrase ? s.index : -1;
  if (i < 0) i = findPhrase(content, s.phrase, blockedRanges(content));
  if (i < 0) return content;
  return `${content.slice(0, i)}[${content.slice(i, i + s.phrase.length)}](${s.url})${content.slice(i + s.phrase.length)}`;
}
