/**
 * Link audit (pure). Same rules as Polaris, with two fixes: images are not counted as links, and
 * absolute URLs on our own host count as internal and are normalised to their path.
 */

export interface AuditedLink {
  anchor: string;
  url: string;
  type: "internal" | "external";
  rel?: "dofollow" | "nofollow";
}

export interface DuplicateLink {
  url: string;
  count: number;
  type: "internal" | "external";
}

export interface LinkAudit<M = Record<string, unknown>> {
  meta: M;
  internal: number;
  external: number;
  links: AuditedLink[];
  duplicates: DuplicateLink[];
}

export function classify(url: string, host?: string): "internal" | "external" | null {
  const u = url.trim();
  if (!u || u.startsWith("#") || /^(mailto|tel):/i.test(u)) return null;
  if (u.startsWith("/")) return "internal";
  if (/^https?:\/\//i.test(u)) return host && u.toLowerCase().includes(host.toLowerCase()) ? "internal" : "external";
  return null;
}

/** Path form used to compare internal links: host stripped, lowercased, no trailing slash. */
export function normalizeUrl(url: string, host?: string) {
  let u = url.trim().toLowerCase();
  if (host) u = u.replace(new RegExp(`^https?://(www\\.)?${host.replace(/^www\./, "").replace(/\./g, "\\.")}`), "");
  u = u.split("#")[0]!.split("?")[0]!;
  return u.length > 1 ? u.replace(/\/$/, "") : u;
}

export function extractLinks(text: string, host?: string): AuditedLink[] {
  const out: AuditedLink[] = [];
  const mdRe = /(!?)\[([^\]]*)\]\(([^)\s]+)(?:\s+"([^"]*)")?\)/g;
  for (const m of text.matchAll(mdRe)) {
    if (m[1] === "!") continue; // image
    const type = classify(m[3]!, host);
    if (!type) continue;
    out.push({ anchor: m[2]!.trim(), url: m[3]!.trim(), type, ...(type === "external" ? { rel: /nofollow/i.test(m[4] ?? "") ? "nofollow" : "dofollow" } : {}) });
  }
  const bare = text.replace(mdRe, " ");
  for (const m of bare.matchAll(/(https?:\/\/[^\s)<>"'\\]+)/g)) {
    const url = m[1]!.replace(/[.,;]+$/, "");
    const type = classify(url, host);
    if (!type) continue;
    out.push({ anchor: m[1]!, url, type, ...(type === "external" ? { rel: "nofollow" as const } : {}) });
  }
  return out;
}

export function findDuplicates(links: AuditedLink[], host?: string): DuplicateLink[] {
  const counts = new Map<string, DuplicateLink>();
  for (const l of links) {
    const key = l.type === "internal" ? normalizeUrl(l.url, host) : l.url.trim().toLowerCase().replace(/\/$/, "");
    const d = counts.get(key) ?? { url: key, count: 0, type: l.type };
    d.count++;
    counts.set(key, d);
  }
  return [...counts.values()].filter((d) => d.count > 1);
}

export function auditText<M>(text: string, meta: M, host?: string): LinkAudit<M> {
  const links = extractLinks(text, host);
  return {
    meta,
    internal: links.filter((l) => l.type === "internal").length,
    external: links.filter((l) => l.type === "external").length,
    links,
    duplicates: findDuplicates(links, host),
  };
}
