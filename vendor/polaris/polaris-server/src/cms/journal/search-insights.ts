/**
 * Turns Search Console rows into a to-do list (pure). Click gains are estimates from a typical
 * click-through curve, meant for ordering the work, not for reporting.
 */
export interface SearchRow {
  page: string;
  query: string;
  clicks: number;
  impressions: number;
  position: number;
}
export type InsightKind = "near-top" | "low-ctr" | "falling" | "split" | "not-covered";
export interface Insight {
  kind: InsightKind;
  page: string;
  query: string;
  impressions: number;
  clicks: number;
  position: number;
  /** Estimated extra clicks in 28 days if fixed; for `falling`, the clicks lost. */
  gain: number;
  action: string;
}

const CURVE = [0.27, 0.15, 0.1, 0.07, 0.05, 0.04, 0.03, 0.025, 0.02, 0.018];
export const expectedCtr = (position: number) => (position > 10 ? 0.008 : CURVE[Math.max(0, Math.round(position) - 1)]!);

const fold = (s: string) => s.toLowerCase().normalize("NFKD").replace(/[̀-ͯ]/g, "").replace(/ł/g, "l");

export function searchInsights(now: SearchRow[], before: SearchRow[], textOf: (page: string) => string | undefined): Insight[] {
  const out: Insight[] = [];
  const round = (n: number) => Math.max(0, Math.round(n));

  for (const r of now) {
    if (r.impressions < 50) continue;
    const ctr = r.clicks / r.impressions;
    const text = textOf(r.page);
    const base = { page: r.page, query: r.query, impressions: r.impressions, clicks: r.clicks, position: Math.round(r.position * 10) / 10 };
    const missing = text === undefined ? [] : fold(r.query).split(/\s+/).filter((w) => w.length > 3 && !fold(text).includes(w.slice(0, Math.max(4, w.length - 2))));
    if (missing.length && r.position > 3) {
      out.push({ ...base, kind: "not-covered", gain: round(r.impressions * (expectedCtr(3) - ctr)), action: `The article never mentions "${missing.join(", ")}". Add a short section that answers this search.` });
    } else if (r.position > 3.5 && r.position <= 20) {
      out.push({ ...base, kind: "near-top", gain: round(r.impressions * (expectedCtr(3) - ctr)), action: "Close to the top. Answer this search in its own section and link here from two or three related articles." });
    } else if (r.position <= 3.5 && r.impressions >= 100 && ctr < expectedCtr(r.position) / 2) {
      out.push({ ...base, kind: "low-ctr", gain: round(r.impressions * (expectedCtr(r.position) - ctr)), action: "It ranks well but few people click. Rewrite the search title and description to match what they want." });
    }
  }

  const sum = (rows: SearchRow[]) => {
    const m = new Map<string, { clicks: number; impressions: number; weighted: number }>();
    for (const r of rows) {
      const p = m.get(r.page) ?? { clicks: 0, impressions: 0, weighted: 0 };
      p.clicks += r.clicks;
      p.impressions += r.impressions;
      p.weighted += r.position * r.impressions;
      m.set(r.page, p);
    }
    return m;
  };
  const cur = sum(now);
  for (const [page, was] of sum(before)) {
    const is = cur.get(page) ?? { clicks: 0, impressions: 0, weighted: 0 };
    if (was.clicks >= 10 && is.clicks <= was.clicks * 0.7) {
      out.push({ kind: "falling", page, query: "", impressions: is.impressions, clicks: is.clicks, position: is.impressions ? Math.round((is.weighted / is.impressions) * 10) / 10 : 0, gain: was.clicks - is.clicks, action: `Clicks went from ${was.clicks} to ${is.clicks}. If the topic is not just out of season, update the facts and compare with the pages that now rank higher.` });
    }
  }

  const byQuery = new Map<string, SearchRow[]>();
  for (const r of now) byQuery.set(r.query, [...(byQuery.get(r.query) ?? []), r]);
  for (const [query, rows] of byQuery) {
    const total = rows.reduce((n, r) => n + r.impressions, 0);
    const big = rows.filter((r) => r.impressions >= total * 0.25).sort((a, b) => a.position - b.position);
    if (total < 50 || big.length < 2 || big[0]!.position <= 3) continue;
    const best = big[0]!;
    const clicks = rows.reduce((n, r) => n + r.clicks, 0);
    out.push({ kind: "split", page: best.page, query, impressions: total, clicks, position: Math.round(best.position * 10) / 10, gain: round(total * expectedCtr(3) - clicks), action: `Google switches between ${big.length} of your pages: ${big.map((r) => r.page).join(", ")}. Make this one the main page, link the others to it, or merge them.` });
  }
  return out.sort((a, b) => b.gain - a.gain).slice(0, 100);
}
