import crypto from 'node:crypto';
import type { AstroCookies } from 'astro';
import { and, count, desc, eq, gt, lt, ne, or } from 'drizzle-orm';
import { getDb } from '@cms/db/client';
import { studioLogins, studioSessions } from '@cms/db/security-schema';
import { site } from '@cms/site';
import { verifyApiKey } from './api-keys';
import { ipBucket, visitorIp } from './visitor-ip';

/**
 * Studio auth. One admin from ADMIN_USERNAME / ADMIN_PASSWORD. Each sign-in gets its own random session,
 * stored hashed in Postgres, so signing out really ends it and other devices can be signed out. A session
 * ends after 30 days, after 7 days without use, or when the username, password or STUDIO_SESSION_SECRET
 * changes. Agents use hashed API keys. If the database cannot be read, nobody is signed in.
 */
export const SESSION_COOKIE = 'studio_session';
export const SESSION_MAX_AGE = 60 * 60 * 24 * 30;
/** Safari refuses Secure cookies on http://localhost, so only a site on this computer goes without. */
const LOCAL_SITE = /^http:\/\/(localhost|127\.0\.0\.1)(:|\/|$)/.test(site.url);
const SESSION_IDLE_MS = 7 * 86_400_000;
const TOUCH_MS = 5 * 60_000;

const env = (k: string) => process.env[k] ?? '';
const sha256 = (s: string) => crypto.createHash('sha256').update(s).digest('hex');
const ago = (ms: number) => new Date(Date.now() - ms);

export function safeEqual(a: string, b: string) {
  return crypto.timingSafeEqual(Buffer.from(sha256(a)), Buffer.from(sha256(b)));
}

export const studioConfigured = () => Boolean(env('ADMIN_USERNAME') && env('ADMIN_PASSWORD'));

const credential = () =>
  crypto.createHmac('sha256', env('ADMIN_PASSWORD')).update(`polaris-studio-v2:${env('ADMIN_USERNAME')}:${env('STUDIO_SESSION_SECRET')}`).digest('hex');

/**
 * Cookie-authenticated writes must come from this site. Browsers send Origin on every POST and a page
 * cannot fake it, or Host; scripts with an API key send neither cookie nor Origin and are not affected.
 */
export function sameOrigin(request: Request) {
  const fetchSite = request.headers.get('sec-fetch-site');
  if (fetchSite && fetchSite !== 'same-origin' && fetchSite !== 'none') return false;
  const origin = request.headers.get('origin');
  if (!origin) return true;
  try {
    const host = new URL(origin).host;
    return host === request.headers.get('host') || host === new URL(site.url).host;
  } catch {
    return false;
  }
}

export function checkCredentials(username: string, password: string) {
  if (!studioConfigured()) return false;
  // Evaluate both so timing doesn't reveal which half was wrong.
  const u = safeEqual(username, env('ADMIN_USERNAME'));
  const p = safeEqual(password, env('ADMIN_PASSWORD'));
  return u && p;
}

/* ── Sessions ───────────────────────────────────────────────────────── */

export interface StudioSession {
  id: number;
}

const alive = () => and(gt(studioSessions.expiresAt, new Date()), gt(studioSessions.lastSeenAt, ago(SESSION_IDLE_MS)), eq(studioSessions.credential, credential()));

/** The signed-in session, or null. Always await it: a bare Promise is truthy. */
export async function getSession(cookies: AstroCookies): Promise<StudioSession | null> {
  const token = cookies.get(SESSION_COOKIE)?.value;
  if (!token || !/^[0-9a-f]{64}$/.test(token) || !studioConfigured()) return null;
  try {
    const db = getDb();
    const [row] = await db
      .select({ id: studioSessions.id, lastSeenAt: studioSessions.lastSeenAt })
      .from(studioSessions)
      .where(and(eq(studioSessions.tokenHash, sha256(token)), alive()))
      .limit(1);
    if (!row) return null;
    if (Date.now() - row.lastSeenAt.getTime() > TOUCH_MS) {
      void db.update(studioSessions).set({ lastSeenAt: new Date() }).where(eq(studioSessions.id, row.id)).catch(() => {});
    }
    return { id: row.id };
  } catch {
    console.error('[polaris] Session check failed; inspect database availability and migrations.');
    return null;
  }
}

const agentOf = (request: Request) => (request.headers.get('user-agent') ?? '').slice(0, 300);

export async function startSession(request: Request, cookies: AstroCookies) {
  const db = getDb();
  // A browser that signs in again replaces its own session, and dead rows are cleared on the way.
  await endSession(cookies);
  await db.delete(studioSessions).where(or(lt(studioSessions.expiresAt, new Date()), lt(studioSessions.lastSeenAt, ago(SESSION_IDLE_MS)), ne(studioSessions.credential, credential())));
  const token = crypto.randomBytes(32).toString('hex');
  await db.insert(studioSessions).values({
    tokenHash: sha256(token),
    credential: credential(),
    ip: clientIp(request).slice(0, 64),
    userAgent: agentOf(request),
    expiresAt: new Date(Date.now() + SESSION_MAX_AGE * 1000),
  });
  cookies.set(SESSION_COOKIE, token, { httpOnly: true, secure: !LOCAL_SITE, sameSite: 'lax', path: '/', maxAge: SESSION_MAX_AGE });
}

/** Deletes the session row as well as the cookie, so a copied cookie stops working too. */
export async function endSession(cookies: AstroCookies) {
  const token = cookies.get(SESSION_COOKIE)?.value;
  if (token) await getDb().delete(studioSessions).where(eq(studioSessions.tokenHash, sha256(token)));
  cookies.delete(SESSION_COOKIE, { path: '/' });
}

export async function listSessions(currentId: number) {
  const rows = await getDb().select().from(studioSessions).where(alive()).orderBy(desc(studioSessions.lastSeenAt)).limit(50);
  return rows.map((r) => ({
    id: r.id,
    ip: r.ip,
    userAgent: r.userAgent,
    createdAt: r.createdAt.toISOString(),
    lastSeenAt: r.lastSeenAt.toISOString(),
    current: r.id === currentId,
  }));
}

export const revokeSession = (id: number) => getDb().delete(studioSessions).where(eq(studioSessions.id, id));
export const revokeOtherSessions = (currentId: number) => getDb().delete(studioSessions).where(ne(studioSessions.id, currentId));

/* ── API access ─────────────────────────────────────────────────────── */

/** Session cookie (Studio in the browser) OR an API key in `Authorization: Bearer` / `x-api-key`. */
export async function isAuthorizedRequest(request: Request, cookies: AstroCookies, need: 'read' | 'write' = 'write') {
  if (await getSession(cookies)) return sameOrigin(request);
  const auth = request.headers.get('authorization') ?? '';
  const key = auth.toLowerCase().startsWith('bearer ') ? auth.slice(7).trim() : (request.headers.get('x-api-key') ?? '').trim();
  return key ? verifyApiKey(key, need).catch(() => false) : false;
}

/* ── Sign-in log and throttle ───────────────────────────────────────── */

const WINDOW_MS = 15 * 60_000;
const MAX_FAILS = 8;
/** Failures from everywhere at once: each further try waits, but the owner is never locked out. */
const SLOW_AFTER = 40;
const LOG_DAYS = 90;

/**
 * Counts this attempt before the password is checked, so parallel guesses cannot slip under the limit.
 * Returns the attempt id, or null when this address has failed too often.
 */
export async function beginLogin(request: Request): Promise<number | null> {
  const db = getDb();
  const ip = ipBucket(clientIp(request)).slice(0, 64);
  const failsFrom = async () =>
    (await db.select({ n: count() }).from(studioLogins).where(and(eq(studioLogins.ip, ip), eq(studioLogins.ok, false), gt(studioLogins.createdAt, ago(WINDOW_MS)))))[0]?.n ?? 0;
  if ((await failsFrom()) >= MAX_FAILS) return null;
  const [row] = await db.insert(studioLogins).values({ ip, userAgent: agentOf(request) }).returning({ id: studioLogins.id });
  if (!row || (await failsFrom()) > MAX_FAILS) return null;
  const [all] = await db.select({ n: count() }).from(studioLogins).where(and(eq(studioLogins.ok, false), gt(studioLogins.createdAt, ago(WINDOW_MS))));
  if ((all?.n ?? 0) > SLOW_AFTER) await new Promise((r) => setTimeout(r, 1500));
  return row.id;
}

/** Marks the attempt as good and trims the log. */
export async function loginSucceeded(id: number) {
  const db = getDb();
  await db.update(studioLogins).set({ ok: true }).where(eq(studioLogins.id, id));
  await db.delete(studioLogins).where(lt(studioLogins.createdAt, ago(LOG_DAYS * 86_400_000)));
}

export async function listLogins(limit = 20) {
  const rows = await getDb().select().from(studioLogins).orderBy(desc(studioLogins.createdAt)).limit(limit);
  return rows.map((r) => ({ id: r.id, ip: r.ip, userAgent: r.userAgent, ok: r.ok, createdAt: r.createdAt.toISOString() }));
}

/** Visitor IP for rate limits: CF-Connecting-IP only when the request really came through Cloudflare. */
export const clientIp = (request: Request) => visitorIp(request.headers);
