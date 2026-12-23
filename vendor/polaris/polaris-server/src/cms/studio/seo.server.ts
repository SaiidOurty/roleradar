import { site } from '@cms/site';
import { getAllArticlesAdmin } from '@cms/journal/articles.server';
import { auditSite } from '@cms/journal/seo-advice';
import { searchInsights, type Insight, type SearchRow } from '@cms/journal/search-insights';
import { googleToken, gscConfigured, siteHost } from './indexing.server';
import { listRedirects } from './redirects.server';
import { ARTICLE_FOLDERS, urlOf } from './site-adapter';

export async function runSiteAudit() {
  const [all, redirects] = await Promise.all([getAllArticlesAdmin(), listRedirects().catch(() => [])]);
  return auditSite(all, { host: siteHost(), href: urlOf, folders: ARTICLE_FOLDERS, redirected: new Set(redirects.map((r) => r.fromPath)) });
}

/* ── Search Console performance ─────────────────────────────────────── */

const property = () => process.env['GOOGLE_SEARCH_CONSOLE_SITE_URL'] || `${site.url}/`;
const day = (back: number) => new Date(Date.now() - back * 86_400_000).toISOString().slice(0, 10);

async function searchRows(token: string, startDate: string, endDate: string): Promise<SearchRow[]> {
  const res = await fetch(`https://searchconsole.googleapis.com/webmasters/v3/sites/${encodeURIComponent(property())}/searchAnalytics/query`, {
    method: 'POST',
    headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
    body: JSON.stringify({ startDate, endDate, dimensions: ['page', 'query'], rowLimit: 25_000 }),
    signal: AbortSignal.timeout(30_000),
  });
  if (!res.ok) throw new Error(`Search Console answered ${res.status}`);
  const data = (await res.json()) as { rows?: { keys: [string, string]; clicks: number; impressions: number; position: number }[] };
  return (data.rows ?? []).map((r) => ({ page: r.keys[0].split('#')[0]!, query: r.keys[1], clicks: r.clicks, impressions: r.impressions, position: r.position }));
}

export interface SearchReport {
  configured: boolean;
  error?: string;
  from?: string;
  to?: string;
  insights: Insight[];
}

let cached: { at: number; report: SearchReport } | null = null;

/** The last 28 full days against the 28 before. Search Console runs about 3 days behind. Kept for 6 hours. */
export async function searchReport(fresh = false): Promise<SearchReport> {
  if (!gscConfigured()) return { configured: false, insights: [] };
  if (!fresh && cached && Date.now() - cached.at < 6 * 3_600_000) return cached.report;
  try {
    const token = await googleToken();
    const [now, before, all] = await Promise.all([searchRows(token, day(30), day(3)), searchRows(token, day(58), day(31)), getAllArticlesAdmin()]);
    const text = new Map(all.map((a) => [new URL(urlOf(a), site.url).href.replace(/\/$/, ''), `${a.title} ${a.seoTitle} ${a.excerpt} ${a.content}`]));
    const report: SearchReport = { configured: true, from: day(30), to: day(3), insights: searchInsights(now, before, (page) => text.get(page.replace(/\/$/, ''))) };
    cached = { at: Date.now(), report };
    return report;
  } catch (e) {
    console.error('[polaris] Search Console report failed.');
    return { configured: true, insights: [], error: e instanceof Error && /^Search Console|^Google token \d+/.test(e.message) ? e.message.slice(0, 40) : 'Could not reach Search Console' };
  }
}

