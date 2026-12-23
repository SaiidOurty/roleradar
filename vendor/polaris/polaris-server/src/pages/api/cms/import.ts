import { cmsAction, fail, json } from "@cms/studio/route";
import { fullBackup } from "@cms/studio/backup.server";
import { copyPicture, importPost, missingPictures, redirectCategories, takenSlugs } from "@cms/studio/import.server";
import type { ImportPost } from "@cms/journal/wxr";

export const prerender = false;

const text = (v: unknown, max = 2000) => (typeof v === "string" ? v.slice(0, max) : "");
const texts = (v: unknown, max = 200) => (Array.isArray(v) ? v.filter((x): x is string => typeof x === "string").slice(0, max) : []);
const web = (v: unknown) => (/^https?:\/\/[^\s]+$/i.test(text(v)) ? text(v) : "");
const object = (v: unknown) => (v && typeof v === "object" && !Array.isArray(v) ? (v as Record<string, unknown>) : {});

/** The post as sent by the import page, with every field forced to its type. */
function readPost(v: unknown): ImportPost | null {
  const p = object(v);
  const siteUrl = web(p["siteUrl"]);
  if (!siteUrl || !text(p["slug"]) || !text(p["title"])) return null;
  const featured = object(p["featured"]);
  return {
    wpId: Number(p["wpId"]) || 0,
    type: text(p["type"], 40),
    title: text(p["title"], 400),
    slug: text(p["slug"], 200),
    lang: text(p["lang"], 10),
    translationKey: text(p["translationKey"], 120),
    status: p["status"] === "published" || p["status"] === "scheduled" ? p["status"] : "draft",
    publishedAt: text(p["publishedAt"], 40) || null,
    modifiedAt: text(p["modifiedAt"], 40) || null,
    content: text(p["content"], 4_000_000),
    excerpt: text(p["excerpt"]),
    author: text(p["author"], 120),
    categories: texts(p["categories"], 20),
    tags: texts(p["tags"], 100),
    seoTitle: text(p["seoTitle"], 200),
    metaDescription: text(p["metaDescription"], 400),
    focusKeyword: text(p["focusKeyword"], 120),
    noindex: p["noindex"] === true,
    canonicalUrl: web(p["canonicalUrl"]).slice(0, 500),
    featured: web(featured["url"]) ? { url: web(featured["url"]), alt: text(featured["alt"], 300) } : null,
    oldUrl: web(p["oldUrl"]),
    siteUrl,
    imageHosts: texts(p["imageHosts"], 50),
    images: Object.fromEntries(Object.entries(object(p["images"])).slice(0, 2000).map(([id, im]) => [id, { url: text(object(im)["url"]), alt: text(object(im)["alt"], 300), caption: text(object(im)["caption"], 500) }])),
    gallery: Array.isArray(p["gallery"]) ? p["gallery"].map(Number).filter(Number.isInteger).slice(0, 500) : [],
    footnotes: text(p["footnotes"], 200_000),
    links: Object.fromEntries(Object.entries(object(p["links"])).filter(([, to]) => to === "" || (typeof to === "string" && /^\/(?![/\\])/.test(to))).slice(0, 5000)) as Record<string, string>,
    notes: texts(p["notes"], 20),
  };
}

/**
 * Import from WordPress, one post at a time: taken · start · pictures {post} · picture {src, alt, siteUrl, from} ·
 * save {post, replace, redirects} · categories {list}. Needs a signed-in admin: it makes the server download files.
 */
export const POST = cmsAction(
  async (_ctx, body) => {
    switch (body.action) {
      case "taken":
        return json({ slugs: await takenSlugs() });
      case "start": {
        const b = await fullBackup("manual");
        return b.id ? json({ ok: true, count: b.count }) : fail("The snapshot could not be saved, so nothing was imported", 500);
      }
      case "pictures": {
        const post = readPost(body.post);
        return post ? json({ pictures: await missingPictures(post) }) : fail("post is required");
      }
      case "picture": {
        const siteUrl = web(body.siteUrl);
        return siteUrl ? json(await copyPicture({ src: text(body.src), alt: text(body.alt, 300), siteUrl, from: web(body.from) })) : fail("siteUrl is required");
      }
      case "save": {
        const post = readPost(body.post);
        return post ? json(await importPost(post, { replace: body.replace === true, redirects: body.redirects !== false })) : fail("post is required");
      }
      case "categories": {
        const list = Array.isArray(body.list) ? body.list.map((x) => ({ path: text(object(x)["path"], 500), url: text(object(x)["url"], 500) })).filter((x) => x.path.startsWith("/") && /^\/(?![/\\])/.test(x.url)) : [];
        return json({ redirects: await redirectCategories(list.slice(0, 500)) });
      }
      default:
        return fail("Unknown action");
    }
  },
  { session: true },
);
