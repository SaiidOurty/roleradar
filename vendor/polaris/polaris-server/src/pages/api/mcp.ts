import type { APIRoute } from "astro";
import { verifyApiKey } from "@cms/studio/api-keys";
import { handleRpc } from "@cms/studio/mcp.server";
import { BodyTooLarge, json, limitBody } from "@cms/studio/route";

export const prerender = false;

/**
 * MCP endpoint (Streamable HTTP, stateless, JSON answers). API key only: a browser session is never
 * accepted here, so another website cannot use the admin's cookie.
 */
export const POST: APIRoute = async ({ request }) => {
  const auth = request.headers.get("authorization") ?? "";
  const key = auth.toLowerCase().startsWith("bearer ") ? auth.slice(7).trim() : "";
  const canRead = key ? await verifyApiKey(key, "read").catch(() => false) : false;
  if (!canRead) return new Response(JSON.stringify({ error: "Send an API key: Authorization: Bearer <key>" }), { status: 401, headers: { "Content-Type": "application/json", "Cache-Control": "no-store", "WWW-Authenticate": "Bearer" } });
  const canWrite = await verifyApiKey(key, "write").catch(() => false);
  let body: unknown;
  try {
    body = await limitBody(request, 4 * 1024 * 1024).json();
  } catch (e) {
    const big = e instanceof BodyTooLarge;
    return json({ jsonrpc: "2.0", id: null, error: { code: big ? -32600 : -32700, message: big ? "Request is too large" : "Parse error" } }, big ? 413 : 400);
  }
  if (!body || typeof body !== "object" || Array.isArray(body)) return json({ jsonrpc: "2.0", id: null, error: { code: -32600, message: "Send one JSON-RPC message" } }, 400);
  const answer = await handleRpc(body, canWrite);
  return answer ? json(answer) : new Response(null, { status: 202 });
};

/** No server-sent stream: clients fall back to plain POST. */
export const GET: APIRoute = () => new Response(null, { status: 405, headers: { Allow: "POST" } });
export const DELETE = GET;
