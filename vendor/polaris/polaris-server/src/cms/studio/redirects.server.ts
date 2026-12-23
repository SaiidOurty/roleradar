import { count, desc, eq, lt, sql } from 'drizzle-orm';
import { getDb } from '@cms/db/client';
import { notFound, redirects } from '@cms/db/seo-schema';
import { site } from '@cms/site';
import { REDIRECT_FOLDERS } from './site-adapter';

/** Redirects and the log of missing pages. Looked up only when a page answers 404, so normal pages pay nothing. */
export class RedirectError extends Error {
  readonly status = 400;
}

export const REDIRECT_CODES = [301, 302, 410] as const;
const RESERVED = /^\/(studio|api)(\/|$)/;
const MAX_LOGGED_PATHS = 5000;
/** Scanners looking for other software; logging them would bury the real mistakes. */
const NOISE = /\.(php|asp|aspx|jsp|cgi|env|git|sql|bak|ini|ya?ml|map|zip|gz)\b|\/(wp-|\.|cgi-bin|vendor|xmlrpc|phpmyadmin)/i;

/** "/Blog/Old-Post/?x=1" and "https://site/blog/old-post" → "/blog/old-post" */
export function cleanPath(input: string): string {
  let path = input.trim();
  try {
    const u = new URL(path, site.url);
    if (u.host !== new URL(site.url).host) return '';
    path = decodeURI(u.pathname);
  } catch {
    return '';
  }
  path = path.toLowerCase().replace(/\/{2,}/g, '/').replace(/\/+$/, '');
  return path.slice(0, 500);
}

export interface RedirectRow {
  id: number;
  fromPath: string;
  toUrl: string;
  code: number;
  auto: boolean;
  hits: number;
  lastHitAt: string | null;
}
export interface MissingRow {
  path: string;
  hits: number;
  referrer: string;
  lastAt: string;
}

export async function listRedirects(): Promise<RedirectRow[]> {
  const rows = await getDb().select().from(redirects).orderBy(desc(redirects.createdAt)).limit(2000);
  return rows.map(({ createdAt: _c, lastHitAt, ...r }) => ({ ...r, lastHitAt: lastHitAt?.toISOString() ?? null }));
}

export async function listNotFound(limit = 200): Promise<MissingRow[]> {
  const rows = await getDb().select().from(notFound).orderBy(desc(notFound.hits), desc(notFound.lastAt)).limit(limit);
  return rows.map((r) => ({ path: r.path, hits: r.hits, referrer: r.referrer, lastAt: r.lastAt.toISOString() }));
}

/** Adds or replaces the redirect for a path, and re-points older redirects so nobody hops twice. */
export async function saveRedirect(input: { from: string; to: string; code?: number; auto?: boolean }) {
  const from = cleanPath(input.from);
  const code = (REDIRECT_CODES as readonly number[]).includes(Number(input.code)) ? Number(input.code) : 301;
  if (!from) throw new RedirectError('The old address must be a path on this site, for example /blog/old-post');
  if (RESERVED.test(from)) throw new RedirectError('The admin and API addresses cannot be redirected');
  if (REDIRECT_FOLDERS && !REDIRECT_FOLDERS.some((f) => from.startsWith(`${f}/`))) throw new RedirectError(`On this site only addresses under ${REDIRECT_FOLDERS.join(' or ')} can be redirected here`);
  let to = input.to.trim();
  if (code === 410) to = '';
  else {
    if (!/^\/(?![/\\])/.test(to) && !/^https?:\/\//i.test(to)) throw new RedirectError('The new address must start with / or https://');
    if (cleanPath(to) === from) throw new RedirectError('A page cannot redirect to itself');
  }
  const db = getDb();
  const target = cleanPath(to);
  if (code !== 410 && target) {
    const [next] = await db.select().from(redirects).where(eq(redirects.fromPath, target)).limit(1);
    if (next && next.code !== 410) {
      if (cleanPath(next.toUrl) === from) throw new RedirectError('That would make a loop: the new address already redirects back');
      to = next.toUrl;
    }
  }
  await db
    .insert(redirects)
    .values({ fromPath: from, toUrl: to.slice(0, 1000), code, auto: input.auto === true })
    .onConflictDoUpdate({ target: redirects.fromPath, set: { toUrl: to.slice(0, 1000), code, auto: input.auto === true } });
  if (code !== 410) {
    for (const r of await db.select({ id: redirects.id, toUrl: redirects.toUrl }).from(redirects)) {
      if (cleanPath(r.toUrl) === from) await db.update(redirects).set({ toUrl: to.slice(0, 1000) }).where(eq(redirects.id, r.id));
    }
  }
  await db.delete(notFound).where(eq(notFound.path, from));
}

export const deleteRedirect = (id: number) => getDb().delete(redirects).where(eq(redirects.id, id));
export const dismissNotFound = (path: string) => getDb().delete(notFound).where(eq(notFound.path, path));

/** A live article moved: send the old address to the new one, and free the new address if it was redirected. */
export async function articleMoved(oldUrl: string, newUrl: string) {
  await getDb().delete(redirects).where(eq(redirects.fromPath, cleanPath(newUrl)));
  await saveRedirect({ from: oldUrl, to: newUrl, auto: true });
}

/** For a request that found nothing: the redirect to send, or null after noting the missing page. */
export async function resolveMissing(request: Request, url: URL): Promise<Response | null> {
  if (!process.env['DATABASE_URL'] || (request.method !== 'GET' && request.method !== 'HEAD')) return null;
  const path = cleanPath(url.pathname);
  if (!path || path === '/404' || RESERVED.test(path)) return null; // /404 is Astro's own rewrite
  try {
    const db = getDb();
    const [r] = await db.select().from(redirects).where(eq(redirects.fromPath, path)).limit(1);
    if (r) {
      void db.update(redirects).set({ hits: sql`${redirects.hits} + 1`, lastHitAt: new Date() }).where(eq(redirects.id, r.id)).catch(() => {});
      if (r.code === 410) return new Response('This page has been removed.', { status: 410, headers: { 'Content-Type': 'text/plain; charset=utf-8', 'Cache-Control': 'public, max-age=300' } });
      const to = r.toUrl.includes('?') || !url.search ? r.toUrl : r.toUrl + url.search;
      return new Response(null, { status: r.code, headers: { Location: to, 'Cache-Control': 'public, max-age=300' } });
    }
    if (!NOISE.test(path)) await noteMissing(path, request.headers.get('referer') ?? '');
  } catch {
    /* A missing table or database must never turn a 404 into a 500. */
  }
  return null;
}

async function noteMissing(path: string, referer: string) {
  const db = getDb();
  let referrer = '';
  try {
    const u = new URL(referer);
    referrer = (u.origin + u.pathname).slice(0, 500); // no query string: it can hold personal data
  } catch {}
  const [known] = await db.update(notFound).set({ hits: sql`${notFound.hits} + 1`, lastAt: new Date(), ...(referrer ? { referrer } : {}) }).where(eq(notFound.path, path)).returning({ path: notFound.path });
  if (known) return;
  const [n] = await db.select({ n: count() }).from(notFound);
  if ((n?.n ?? 0) >= MAX_LOGGED_PATHS) {
    await db.delete(notFound).where(lt(notFound.lastAt, new Date(Date.now() - 30 * 86_400_000)));
    return;
  }
  await db.insert(notFound).values({ path, referrer }).onConflictDoNothing();
}
