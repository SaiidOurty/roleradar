"use client";

import type { ApiKeyRecord } from "@cms/studio/api-keys";
import { CATEGORIES, INTENTS, categoryLabel, BLOG_LANGS, DEFAULT_LANG, journalPath } from "@cms/journal/config";
import { PageHeader, Panel } from "../ui";
import { Icon } from "../icons";
import { ApiKeys, CodeBlock } from "../tools/ApiKeys";


const code = "rounded-sm bg-sunken px-1 py-0.5 font-mono text-[0.78rem] text-ink";

const ACTIONS: [string, string][] = [
  ["list", "Live articles as link targets: id, lang, title, slug, url, absoluteUrl, category, translationKey, isPillar, intent, focusKeyword, publishedAt. Optional { lang: \"en\" | \"pl\" }."],
  ["list-all", "Every article, drafts and scheduled included (no body). Optional { lang }."],
  ["get", "One full article: { id }."],
  ["save", "Create, or update when post.id is set: { post }. Returns { id, lang, slug, status, translationKey, url, absoluteUrl, seoScore }."],
  ["set-status", "{ id, status, publishedAt? }; scheduled needs publishedAt."],
  ["delete", "{ id }. A pre-delete backup is kept."],
  ["recompute-scores", "Re-runs the SEO score on every article."],
];

/** API keys + documentation. Keys are loaded by the page and passed in. */
export function ApiDocs({ keys, loadError, siteUrl }: { keys: ApiKeyRecord[]; loadError?: string | undefined; siteUrl: string }) {
  const FIELDS: [string, React.ReactNode][] = [
    [
      "lang",
      <>
        {BLOG_LANGS.map((l, i) => (
          <span key={l}>
            {i > 0 && ", "}
            <code className={code}>{l}</code> (<code className={code}>{journalPath(l)}</code>)
          </span>
        ))}
        . Default: <code className={code}>{DEFAULT_LANG}</code>. Slugs are unique per language.
      </>,
    ],
    ["translationOf", "Optional id of the same post in the other language: pairs the two (hreflang and the language switch link them). Its translation key is reused or created."],
    ["translationKey", "Optional shared key for a post and its translation; \"\" removes the pairing. translationOf is easier."],
    ["title", "Required. Up to 200 characters."],
    ["slug", "Optional; derived from the title. Keep it to the focus keyword."],
    ["content", "Markdown body: GFM tables, footnotes, fenced code (```ts), ```chart blocks and figures: ![alt](/media/… \"caption\"). Raw HTML is dropped. Use ## for sections."],
    ["excerpt", "Card and list summary, up to 600 characters."],
    ["metaDescription", "Search snippet; falls back to the excerpt."],
    ["focusKeyword", "Drives the SEO score."],
    ["seoTitle", "Title for search results, if it should differ from title. Keeps its saved value when left out."],
    ["canonicalUrl", "Full address of the original, only for republished text. Keeps its saved value when left out."],
    ["noindex", "true hides the article from search engines. Keeps its saved value when left out."],
    [
      "category",
      <>
        One of{" "}
        {CATEGORIES.map((c, i) => (
          <span key={c.key}>
            {i > 0 && ", "}
            <code className={code}>{c.key}</code> ({categoryLabel(c.key)})
          </span>
        ))}
        .
      </>,
    ],
    ["categories", "Optional array of the same keys; the first is the primary category and overrides category."],
    ["tags", "Up to 20 strings."],
    ["summary", "Key takeaways: up to 8 strings."],
    ["featuredImage", "URL from /api/cms/upload. Also the post's social image; without one the post has no share image. External image hosts are blocked by the CSP: upload instead."],
    ["featuredImageAlt", "Alt text for the featured image."],
    ["authorName, authorBio", "Optional; default to the author in polaris.config.json."],
    [
      "intent",
      <>
        {INTENTS.map((t, i) => (
          <span key={t}>
            {i > 0 && ", "}
            <code className={code}>{t}</code>
          </span>
        ))}
        . Set it on every article.
      </>,
    ],
    ["isPillar", "true for a broad guide that other articles support."],
    ["isHighlighted", "true to feature it among the highlighted articles."],
    ["pillarId", "id of the pillar this article belongs to (ignored on pillars)."],
    [
      "status",
      <>
        <code className={code}>draft</code>, <code className={code}>scheduled</code> or <code className={code}>published</code>.
      </>,
    ],
    ["publishedAt", "ISO 8601 time; required for scheduled, optional backdate for published."],
  ];

  const curl = `curl -X POST ${siteUrl}/api/cms/posts \\
  -H "Authorization: Bearer sc_YOUR_KEY" \\
  -H "Content-Type: application/json" \\
  -d '{
    "action": "save",
    "post": {
      "lang": "en",
      "title": "How a static Astro site keeps LCP under a second",
      "content": "## The budget\\n\\nMarkdown body…",
      "excerpt": "What the home page loads first, what waits for the load event, and the numbers.",
      "metaDescription": "How a static Astro build with deferred motion keeps Largest Contentful Paint under a second on a throttled phone, with the Lighthouse numbers.",
      "focusKeyword": "astro lcp",
      "category": "${CATEGORIES.find((c) => c.key === "building")?.key ?? CATEGORIES[0].key}",
      "intent": "informational",
      "isPillar": false,
      "tags": ["astro", "performance"],
      "summary": ["Motion loads after the load event"],
      "featuredImage": "/media/…/lighthouse.webp",
      "featuredImageAlt": "Lighthouse report for the home page",
      "status": "draft"
    }
  }'`;

  const upload = `curl -X POST ${siteUrl}/api/cms/upload \\
  -H "Authorization: Bearer sc_YOUR_KEY" \\
  -F "file=@lighthouse.png" -F "alt=Lighthouse report for the home page"
# → { "id", "url": "/media/<id>/lighthouse.webp", "absoluteUrl", "width", "height", "size", "alt" }`;

  return (
    <div className="space-y-6">
      <PageHeader title="API keys" description="Let agents and automations write to the blog. Each key is shown once, stored only as a hash, and can be revoked at any time." />


      <ApiKeys initial={keys} loadError={loadError} />

      <Panel title="Connect an AI agent" description="Polaris is an MCP server. The agent gets the SEO score, advice and link ideas back with every save, and a list of what to fix next. It cannot delete anything.">
        <div className="space-y-4">
          <CodeBlock label="Claude Code" code={`claude mcp add --transport http polaris ${siteUrl}/api/mcp --header "Authorization: Bearer YOUR_KEY"`} />
          <CodeBlock label="Good first request" code="Use Polaris. Check the audit and the search opportunities, then tell me the three changes that would help most." />
        </div>
      </Panel>

      <Panel title="Using the API" description="Every endpoint takes POST with JSON and the key in an Authorization: Bearer header (or x-api-key).">
        <div className="space-y-6 text-sm leading-relaxed text-ink-2">
          <section className="space-y-2">
            <h3 className="font-medium text-ink">
              <code className={code}>POST /api/cms/posts</code> with an <code className={code}>action</code>
            </h3>
            <table className="w-full text-left">
              <tbody className="divide-y divide-line">
                {ACTIONS.map(([a, d]) => (
                  <tr key={a}>
                    <td className="w-40 py-1.5 pr-3 align-top">
                      <code className={code}>{a}</code>
                    </td>
                    <td className="py-1.5">{d}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </section>

          <section className="space-y-2">
            <h3 className="font-medium text-ink">Article fields</h3>
            <p>
              <code className={code}>save</code> replaces the whole article: when updating, <code className={code}>get</code> it first and send every field back with your changes.
            </p>
            <dl className="divide-y divide-line">
              {FIELDS.map(([k, v]) => (
                <div key={k} className="grid gap-1 py-1.5 sm:grid-cols-[12rem_1fr]">
                  <dt>
                    <code className={code}>{k}</code>
                  </dt>
                  <dd>{v}</dd>
                </div>
              ))}
            </dl>
          </section>

          <CodeBlock label="Create a draft" code={curl} />

          <section className="space-y-2">
            <h3 className="font-medium text-ink">
              Images: <code className={code}>POST /api/cms/upload</code>
            </h3>
            <p>
              Send multipart form data with a <code className={code}>file</code> field (and optional <code className={code}>alt</code>). The image is resized to 1600px, converted to WebP and
              stored with the site (SVG figures are rasterised to lossless WebP); use the returned URL as <code className={code}>featuredImage</code> or in the body.
            </p>
            <CodeBlock label="Upload an image" code={upload} />
          </section>

          <div className="rounded-sm border border-line bg-sunken px-4 py-3">
            <p className="flex items-center gap-1.5 font-medium text-ink">
              <Icon name="links" size={14} /> Internal linking for agents
            </p>
            <p className="mt-1">
              Before writing, send <code className={code}>{`{"action":"list"}`}</code> to <code className={code}>/api/cms/posts</code> to get every live article with <code className={code}>isPillar</code>{" "}
              and <code className={code}>intent</code>. Link to pillar articles first (<code className={code}>isPillar: true</code>), prefer targets whose intent matches the sentence you are linking from, and set{" "}
              <code className={code}>pillarId</code> when the new article supports a pillar. Link pages in the post&rsquo;s own language.
            </p>
          </div>
        </div>
      </Panel>
    </div>
  );
}
