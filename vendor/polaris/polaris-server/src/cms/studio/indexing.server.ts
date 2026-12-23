import crypto from "node:crypto";
import { site } from "@cms/site";

/* ── IndexNow ───────────────────────────────────────────────────────── */

export const indexNowKey = () => process.env["INDEXNOW_KEY"]?.trim() || "";
export const siteHost = () => new URL(site.url).host;

/** Absolute URLs on our host only (relative paths are resolved against the site URL). */
export function normaliseUrls(urls: unknown[]) {
  const host = siteHost();
  return urls
    .map((u) => String(u ?? "").trim())
    .filter(Boolean)
    .map((u) => (u.startsWith("http") ? u : new URL(u.startsWith("/") ? u : `/${u}`, site.url).href))
    .filter((u) => {
      try {
        return new URL(u).host === host;
      } catch {
        return false;
      }
    });
}

export async function submitIndexNow(urls: string[]) {
  const key = indexNowKey();
  if (!key) return { ok: false, status: 0, error: "INDEXNOW_KEY is not set" };
  const host = siteHost();
  const res = await fetch("https://api.indexnow.org/indexnow", {
    method: "POST",
    headers: { "Content-Type": "application/json; charset=utf-8" },
    body: JSON.stringify({ host, key, keyLocation: `${site.url}/${key}.txt`, urlList: urls }),
  });
  const text = await res.text().catch(() => "");
  return { ok: res.status === 200 || res.status === 202, status: res.status, response: text || null };
}

/** Fire-and-forget ping on publish; no-op without a key. */
export function pingIndexNow(paths: string[]) {
  if (!indexNowKey() || !paths.length) return;
  void submitIndexNow(normaliseUrls(paths)).catch(() => {});
}

/* ── Google Search Console URL Inspection (read-only) ───────────────── */

export const gscConfigured = () => Boolean(process.env["GOOGLE_SERVICE_ACCOUNT_JSON"]);

let tokenCache: { token: string; exp: number } | null = null;

/** Service-account JWT → access token, signed with node:crypto (no google-auth-library). */
export async function googleToken() {
  if (tokenCache && tokenCache.exp > Date.now() + 60_000) return tokenCache.token;
  const creds = JSON.parse(process.env["GOOGLE_SERVICE_ACCOUNT_JSON"]!) as { client_email: string; private_key: string; token_uri?: string };
  const now = Math.floor(Date.now() / 1000);
  const b64 = (o: unknown) => Buffer.from(JSON.stringify(o)).toString("base64url");
  const unsigned = `${b64({ alg: "RS256", typ: "JWT" })}.${b64({
    iss: creds.client_email,
    scope: "https://www.googleapis.com/auth/webmasters.readonly",
    aud: creds.token_uri ?? "https://oauth2.googleapis.com/token",
    iat: now,
    exp: now + 3600,
  })}`;
  const sig = crypto.createSign("RSA-SHA256").update(unsigned).sign(creds.private_key, "base64url");
  const res = await fetch(creds.token_uri ?? "https://oauth2.googleapis.com/token", {
    method: "POST",
    headers: { "Content-Type": "application/x-www-form-urlencoded" },
    body: new URLSearchParams({ grant_type: "urn:ietf:params:oauth:grant-type:jwt-bearer", assertion: `${unsigned}.${sig}` }),
  });
  if (!res.ok) throw new Error(`Google token ${res.status}: ${await res.text()}`);
  const data = (await res.json()) as { access_token: string; expires_in: number };
  tokenCache = { token: data.access_token, exp: Date.now() + data.expires_in * 1000 };
  return data.access_token;
}

export interface InspectionResult {
  url: string;
  verdict: "PASS" | "FAIL" | "NEUTRAL" | "PARTIAL" | "VERDICT_UNSPECIFIED" | "error";
  coverageState?: string | null;
  lastCrawlTime?: string | null;
  robotsTxtState?: string | null;
  indexingState?: string | null;
  googleCanonical?: string | null;
  error?: string;
}

export async function inspectUrl(url: string): Promise<InspectionResult> {
  try {
    const token = await googleToken();
    const res = await fetch("https://searchconsole.googleapis.com/v1/urlInspection/index:inspect", {
      method: "POST",
      headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
      body: JSON.stringify({ inspectionUrl: url, siteUrl: process.env["GOOGLE_SEARCH_CONSOLE_SITE_URL"] || `${site.url}/` }),
    });
    if (!res.ok) return { url, verdict: "error", error: `GSC ${res.status}: ${(await res.text()).slice(0, 300)}` };
    const r = ((await res.json()) as { inspectionResult?: { indexStatusResult?: Record<string, string> } }).inspectionResult?.indexStatusResult ?? {};
    return {
      url,
      verdict: (r["verdict"] as InspectionResult["verdict"]) ?? "NEUTRAL",
      coverageState: r["coverageState"] ?? null,
      lastCrawlTime: r["lastCrawlTime"] ?? null,
      robotsTxtState: r["robotsTxtState"] ?? null,
      indexingState: r["indexingState"] ?? null,
      googleCanonical: r["googleCanonical"] ?? null,
    };
  } catch (e) {
    return { url, verdict: "error", error: e instanceof Error ? e.message : "failed" };
  }
}
