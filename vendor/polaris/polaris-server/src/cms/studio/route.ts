import type { APIContext, APIRoute } from 'astro';
import { getSession, isAuthorizedRequest, sameOrigin } from './auth';

export const json = (data: unknown, status = 200) =>
  new Response(JSON.stringify(data), { status, headers: { 'Content-Type': 'application/json', 'Cache-Control': 'no-store', 'X-Content-Type-Options': 'nosniff' } });
export const fail = (error: string, status = 400) => json({ error }, status);

export class BodyTooLarge extends Error {}

/** The request with its body cut off at `max` bytes, counted as it arrives (Content-Length can lie). */
export function limitBody(request: Request, max: number): Response {
  if (Number(request.headers.get('content-length') ?? 0) > max) throw new BodyTooLarge();
  let seen = 0;
  const counted = request.body?.pipeThrough(
    new TransformStream<Uint8Array, Uint8Array>({
      transform(chunk, out) {
        seen += chunk.byteLength;
        if (seen > max) out.error(new BodyTooLarge());
        else out.enqueue(chunk);
      },
    }),
  );
  return new Response(counted ?? null, { headers: { 'Content-Type': request.headers.get('content-type') ?? '' } });
}

type Handler = (ctx: APIContext, body: Record<string, unknown>) => Promise<Response>;

/** Room for a long article plus its fields; images go through /api/cms/upload. */
const MAX_JSON_BYTES = 4 * 1024 * 1024;

/**
 * POST {action, ...} handler with auth.
 * `session: true` refuses API keys for the whole route (keys, comments, ads, security);
 * `sessionActions` refuses them for single actions; `readActions` are the ones a read-only key may call.
 * Errors with a numeric `status` (ArticleError, CommentError…) are passed through; anything else is a 500.
 */
export function cmsAction(handler: Handler, opts: { session?: boolean; sessionActions?: string[]; readActions?: string[] } = {}): APIRoute {
  return async (ctx) => {
    const session = await getSession(ctx.cookies);
    if (session && !sameOrigin(ctx.request)) return fail('Forbidden origin', 403);
    // Checked before the body is read, so a stranger cannot make the server parse anything.
    if (!session && (opts.session || !(await isAuthorizedRequest(ctx.request, ctx.cookies, 'read')))) return fail('Unauthorized', 401);
    let body: Record<string, unknown> = {};
    try {
      body = (await limitBody(ctx.request, MAX_JSON_BYTES).json()) as Record<string, unknown>;
    } catch (e) {
      return e instanceof BodyTooLarge ? fail('Request is too large', 413) : fail('Body must be JSON');
    }
    if (!body || typeof body !== 'object' || Array.isArray(body)) return fail('Body must be a JSON object');
    if (!session) {
      const action = String(body.action ?? '');
      if (opts.sessionActions?.includes(action)) return fail('This action needs a signed-in admin, not an API key', 403);
      if (!opts.readActions?.includes(action) && !(await isAuthorizedRequest(ctx.request, ctx.cookies, 'write'))) return fail('This API key is read-only', 403);
    }
    try {
      return await handler(ctx, body);
    } catch (e) {
      const status = typeof (e as { status?: unknown }).status === 'number' ? (e as { status: number }).status : 500;
      if (status === 500) console.error('[polaris] CMS request failed; inspect database availability and migrations.');
      return fail(e instanceof Error && status !== 500 ? e.message : 'Something went wrong', status);
    }
  };
}
