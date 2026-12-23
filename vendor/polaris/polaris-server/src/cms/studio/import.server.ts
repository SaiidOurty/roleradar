import { and, eq, inArray } from "drizzle-orm";
import { getDb } from "@cms/db/client";
import { articles, media } from "@cms/db/schema";
import { redirects } from "@cms/db/seo-schema";
import { MAX_CONTENT, saveArticle } from "@cms/journal/articles.write.server";
import { DEFAULT_AUTHOR, articleHref, asLang } from "@cms/journal/config";
import { firstWords, htmlToMarkdown } from "@cms/journal/html-to-markdown";
import { hostOf, linkKey, plain, type ImportPost } from "@cms/journal/wxr";
import { MAX_UPLOAD_BYTES, mediaUrl, storeUpload, UploadError } from "./media.server";
import { articleMoved, cleanPath } from "./redirects.server";
import { FetchError, fetchPublicFile } from "./safe-fetch.server";

/** One post from a WordPress export, saved the same way as a post from the editor. */

/** "https://i0.wp.com/old.com/wp-content/a-300x200.jpg?w=5" → the full picture on the old site. */
export function pictureSource(src: string, siteUrl: string) {
  try {
    let u = new URL(src, `${siteUrl}/`);
    if (/^i\d\.wp\.com$/.test(u.host)) u = new URL(`https:/${u.pathname}`);
    if (!/^https?:$/.test(u.protocol)) return null;
    // WordPress adds the size of the smaller copies it makes to their names.
    const full = u.pathname.replace(/-\d{2,4}x\d{2,4}(\.[a-z]{3,4})$/i, "$1");
    return { host: hostOf(u.href), key: `${u.host.toLowerCase()}${full}`.slice(0, 1000), full: `${u.origin}${full}`, exact: `${u.origin}${u.pathname}` };
  } catch {
    return null;
  }
}
const ownPicture = (src: string, post: ImportPost) => {
  const p = pictureSource(src, post.siteUrl);
  return p && post.imageHosts.includes(p.host) ? p : null;
};

function convert(post: ImportPost, stored: Map<string, string>) {
  const pictures = new Map<string, { src: string; alt: string }>();
  let oldLinks = 0;
  const image = (src: string, alt: string) => {
    const p = ownPicture(src, post);
    if (!p) return src;
    if (!pictures.has(p.key)) pictures.set(p.key, { src: p.exact, alt });
    return stored.get(p.key) ?? p.exact;
  };
  const link = (href: string) => {
    const key = linkKey(href, post.siteUrl);
    if (!key) return href;
    const to = post.links[key];
    if (to === "") return null;
    if (to) return to + (/#[^#]*$/.exec(href)?.[0] ?? "");
    if (/^https?:|^\/\//i.test(href)) oldLinks++;
    return href;
  };
  const r = htmlToMarkdown(post.content, { image, link, images: post.images, gallery: post.gallery, footnotes: post.footnotes });
  const featured = post.featured ? image(post.featured.url, post.featured.alt || post.title) : "";
  return { ...r, featured, pictures, oldLinks };
}

const sources = async (keys: string[]) => {
  if (!keys.length) return new Map<string, string>();
  const rows = await getDb().select({ id: media.id, filename: media.filename, source: media.source }).from(media).where(inArray(media.source, keys));
  return new Map(rows.map((r) => [r.source, mediaUrl(r.id, r.filename)]));
};

const existing = async (post: ImportPost) =>
  (await getDb().select().from(articles).where(and(eq(articles.lang, asLang(post.lang)), eq(articles.slug, post.slug))).limit(1))[0];

/** Which of these addresses already belong to an article. */
export async function takenSlugs() {
  const rows = await getDb().select({ lang: articles.lang, slug: articles.slug }).from(articles);
  return rows.map((r) => `${r.lang}/${r.slug}`);
}

/** The pictures a post still needs. */
export async function missingPictures(post: ImportPost) {
  const { pictures } = convert(post, new Map());
  const have = await sources([...pictures.keys()]);
  return [...pictures].filter(([key]) => !have.has(key)).map(([, p]) => p);
}

/** Copies one picture. `from` is where the old site can be reached now, when its name already points here. */
export async function copyPicture(input: { src: string; alt: string; siteUrl: string; from: string }) {
  const p = pictureSource(input.src, input.siteUrl);
  if (!p) return { error: "The address is not valid", down: false };
  if ((await sources([p.key])).size) return { ok: true };
  const place = (url: string) => {
    if (!input.from || p.host !== hostOf(input.siteUrl)) return url;
    const u = new URL(url);
    return new URL(input.from).origin + u.pathname;
  };
  const load = (url: string) => fetchPublicFile(place(url), { maxBytes: MAX_UPLOAD_BYTES });
  try {
    const file = await load(p.full).catch((e) => {
      if (p.full === p.exact || (e instanceof FetchError && e.down)) throw e;
      return load(p.exact);
    });
    const name = decodeName(p.key) || "image";
    await storeUpload(new File([new Uint8Array(file.body)], name, { type: "" }), plain(input.alt), p.key);
    return { ok: true };
  } catch (e) {
    if (e instanceof FetchError) return { error: e.message, down: e.down };
    if (e instanceof UploadError) return { error: e.message, down: false };
    throw e;
  }
}

export interface ImportResult {
  result: "added" | "replaced" | "skipped" | "failed";
  id?: number;
  url?: string;
  status?: string;
  notes: string[];
}

export async function importPost(post: ImportPost, opt: { replace: boolean; redirects: boolean }): Promise<ImportResult> {
  const before = await existing(post);
  if (before && !opt.replace) return { result: "skipped", id: before.id, notes: ["An article with this address is already here, so it was left as it is."] };

  const dry = convert(post, new Map());
  const stored = await sources([...dry.pictures.keys()]);
  const { markdown, notes: found, featured, pictures, oldLinks } = convert(post, stored);
  const notes = [...post.notes, ...found];
  if (markdown.length > MAX_CONTENT) return { result: "failed", notes: [`The text is longer than ${MAX_CONTENT.toLocaleString("en-GB")} characters. Split it into two posts in WordPress and export again.`] };
  const missing = [...pictures.keys()].filter((k) => !stored.has(k));
  if (missing.length) notes.push(`${missing.length === 1 ? "1 picture was" : `${missing.length} pictures were`} not copied and still ${missing.length === 1 ? "loads" : "load"} from the old site: ${missing.slice(0, 3).map((k) => decodeName(k)).join(", ")}${missing.length > 3 ? "…" : ""}`);
  if (oldLinks) notes.push(`${oldLinks === 1 ? "1 link" : `${oldLinks} links`} to the old site ${oldLinks === 1 ? "has" : "have"} no matching article here.`);
  if ([...stored.keys()].some((k) => /\.gif$/i.test(k))) notes.push("GIF pictures are kept as still pictures.");

  const lang = asLang(post.lang);
  const author = post.author.trim() || DEFAULT_AUTHOR[lang]!.name;
  const input = {
    ...(before ? { id: before.id, summary: before.summary, intent: before.intent, isPillar: before.isPillar, isHighlighted: before.isHighlighted, pillarId: before.pillarId } : {}),
    lang,
    slug: post.slug,
    title: post.title,
    content: markdown,
    excerpt: post.excerpt || firstWords(markdown),
    metaDescription: post.metaDescription,
    focusKeyword: post.focusKeyword,
    seoTitle: post.seoTitle,
    canonicalUrl: post.canonicalUrl,
    noindex: post.noindex,
    categories: post.categories,
    tags: post.tags,
    authorName: author,
    // The site's own bio belongs to the site's own author, never to somebody else.
    authorBio: author === DEFAULT_AUTHOR[lang]!.name ? DEFAULT_AUTHOR[lang]!.bio : before?.authorName === author ? before.authorBio : "",
    featuredImage: featured,
    featuredImageAlt: featured ? post.featured!.alt || post.title : "",
    status: post.status,
    publishedAt: post.publishedAt,
  };
  let saved;
  try {
    saved = await saveArticle({ ...input, translationKey: post.translationKey }, { ping: false });
  } catch (e) {
    if (!post.translationKey || (e as { status?: number }).status !== 409) throw e;
    saved = await saveArticle({ ...input, translationKey: "" }, { ping: false });
    notes.push("It could not be paired with its translation. Pair them in the editor.");
  }
  // Keep the real dates: an old post must not look as if it was written today.
  const now = Date.now();
  const time = (iso: string | null) => (iso && Date.parse(iso) <= now ? new Date(iso) : null);
  const updatedAt = time(post.modifiedAt) ?? time(post.publishedAt);
  const createdAt = time(post.publishedAt) ?? updatedAt;
  if (updatedAt) await getDb().update(articles).set({ updatedAt, ...(before || !createdAt ? {} : { createdAt }) }).where(eq(articles.id, saved.id));

  const url = articleHref(saved.slug, saved.lang);
  if (opt.redirects && post.oldUrl) {
    const problem = await redirectOld(post.oldUrl, url);
    if (problem) notes.push(problem);
  }
  return { result: before ? "replaced" : "added", id: saved.id, url, status: saved.status, notes };
}

const decodeName = (key: string) => {
  const name = key.split("/").at(-1)!;
  try {
    return decodeURIComponent(name);
  } catch {
    return name;
  }
};

/** Old address → new one, unless they are the same or somebody already decided otherwise. */
async function redirectOld(oldUrl: string, url: string): Promise<string | null> {
  let path: string;
  try {
    const u = new URL(oldUrl);
    if (/[?&](p|page_id)=\d/.test(u.search)) return `Its old address (${u.search}) has no name, so it could not get a redirect.`;
    path = u.pathname;
  } catch {
    return null;
  }
  const from = cleanPath(path);
  if (!from || from === cleanPath(url)) return null;
  const [known] = await getDb().select({ toUrl: redirects.toUrl, auto: redirects.auto }).from(redirects).where(eq(redirects.fromPath, from)).limit(1);
  if (known && cleanPath(known.toUrl) === cleanPath(url)) return null;
  if (known && !known.auto) return `The address ${from} already has a redirect you made, so it was left alone.`;
  try {
    await articleMoved(path, url);
    return null;
  } catch (e) {
    return `No redirect from ${from}: ${e instanceof Error ? e.message : "it could not be saved"}.`;
  }
}

/** Old category pages, once at the end. Returns how many got a redirect. */
export async function redirectCategories(list: { path: string; url: string }[]) {
  let done = 0;
  for (const c of list) if (c.path !== cleanPath(c.url) && !(await redirectOld(`https://x.invalid${c.path}`, c.url))) done++;
  return done;
}
