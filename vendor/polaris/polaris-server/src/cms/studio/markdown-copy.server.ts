import type { Article } from '@cms/journal/types';
import { site } from '@cms/site';
import { urlOf } from './site-adapter';

/**
 * Markdown copy of a post (/blog/<slug>.md) for AI assistants and agents: same text, no page furniture.
 * Not a second page for search engines: noindex, with the article as canonical.
 */
export function markdownCopy(a: Article | null, unavailable = false): Response {
  if (!a || a.noindex) return new Response('Not found', { status: unavailable ? 503 : 404, headers: { 'Cache-Control': 'no-store' } });
  const origin = site.url.replace(/\/$/, '');
  const url = a.canonicalUrl || new URL(urlOf(a), site.url).href;
  const head = [`# ${a.title}`, '', `Source: ${url}`, `Author: ${a.authorName || site.name}`, `Published: ${(a.publishedAt ?? a.createdAt).slice(0, 10)}`, `Updated: ${a.updatedAt.slice(0, 10)}`];
  const points = a.summary.length ? ['', '## Key points', '', ...a.summary.map((s) => `- ${s}`)] : [];
  const body = a.content.replace(/(\]\()\/(?!\/)/g, `$1${origin}/`);
  return new Response([...head, ...points, '', a.excerpt, '', body, ''].join('\n'), {
    headers: { 'Content-Type': 'text/markdown; charset=utf-8', 'X-Robots-Tag': 'noindex', Link: `<${url}>; rel="canonical"`, 'Cache-Control': 'public, max-age=300' },
  });
}
