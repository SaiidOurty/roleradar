"use client";

import { useRouter } from "@cms/studio/nav";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { site } from "@cms/site";
import { DEFAULT_LANG, CATEGORIES, DEFAULT_AUTHOR, DEFAULT_CATEGORY, INTENTS, INTENT_LABELS, STUDIO_PATH, articleHref, journalPath, slugify, type BlogLang, type Intent, BLOG_LANGS, langName, categoryLabel } from "@cms/journal/config";
import { insertLink, type LinkSuggestion, type LinkTarget } from "@cms/journal/internal-links";
import { isLive, type Article, type ArticleStatus } from "@cms/journal/types";
import { cms } from "@cms/studio/client";
import { Icon } from "../icons";
import { Panel, StatusTag, Tag, buttonCls, checkboxCls, inputCls, selectCls, textareaCls, timeAgo } from "../ui";
import { MediaPicker } from "../tools/MediaPicker";
import { LinkGeniusPanel } from "./LinkGeniusPanel";
import { MarkdownEditor, type MarkdownEditorHandle } from "./MarkdownEditor";
import { SeoPanel } from "./SeoPanel";

interface Props {
  initial: Article | null;
  linkIndexes: Record<BlogLang, LinkTarget[]>;
  pillars: { id: number; title: string; lang: BlogLang }[];
  /** Every other article, for the translation picker (filtered to the other language). */
  others: { id: number; title: string; lang: BlogLang; translationKey: string }[];
  host: string;
}

interface Form {
  lang: BlogLang;
  /** Id of the paired article in the other language, "" for none. */
  translationOf: string;
  title: string;
  slug: string;
  slugEdited: boolean;
  excerpt: string;
  metaDescription: string;
  focusKeyword: string;
  seoTitle: string;
  canonicalUrl: string;
  noindex: boolean;
  categories: string[];
  tagsText: string;
  authorName: string;
  authorBio: string;
  content: string;
  featuredImage: string;
  featuredImageAlt: string;
  summaryText: string;
  status: ArticleStatus;
  publishedAt: string; // datetime-local value
  intent: Intent;
  isPillar: boolean;
  isHighlighted: boolean;
  pillarId: string;
}

/** ISO → value for <input type="datetime-local"> in the editor's local time. */
const toLocalInput = (iso: string | null) => {
  if (!iso) return "";
  const d = new Date(iso);
  return new Date(d.getTime() - d.getTimezoneOffset() * 60_000).toISOString().slice(0, 16);
};
const fromLocalInput = (v: string) => (v ? new Date(v).toISOString() : null);

function formFrom(a: Article | null, others: Props["others"]): Form {
  const lang = a?.lang ?? DEFAULT_LANG;
  const pair = a?.translationKey ? others.find((o) => o.lang !== lang && o.translationKey === a.translationKey) : undefined;
  return {
    lang,
    translationOf: pair ? String(pair.id) : "",
    title: a?.title ?? "",
    slug: a?.slug ?? "",
    slugEdited: !!a,
    excerpt: a?.excerpt ?? "",
    metaDescription: a && a.metaDescription !== a.excerpt ? a.metaDescription : "",
    focusKeyword: a?.focusKeyword ?? "",
    seoTitle: a?.seoTitle ?? "",
    canonicalUrl: a?.canonicalUrl ?? "",
    noindex: a?.noindex ?? false,
    categories: a?.categories.length ? a.categories : [DEFAULT_CATEGORY],
    tagsText: (a?.tags ?? []).join(", "),
    authorName: a?.authorName ?? DEFAULT_AUTHOR[lang].name,
    authorBio: a?.authorBio ?? DEFAULT_AUTHOR[lang].bio,
    content: a?.content ?? "",
    featuredImage: a?.featuredImage ?? "",
    featuredImageAlt: a?.featuredImageAlt ?? "",
    summaryText: (a?.summary ?? []).join("\n"),
    status: a?.status ?? "draft",
    publishedAt: toLocalInput(a?.publishedAt ?? null),
    intent: a?.intent ?? "informational",
    isPillar: a?.isPillar ?? false,
    isHighlighted: a?.isHighlighted ?? false,
    pillarId: a?.pillarId != null ? String(a.pillarId) : "",
  };
}

const snapshot = (f: Form) => JSON.stringify({ ...f, slugEdited: undefined });

export function ArticleEditor({ initial, linkIndexes, pillars, others, host }: Props) {
  const router = useRouter();
  const [id, setId] = useState<number | null>(initial?.id ?? null);
  const [saved, setSaved] = useState<Article | null>(initial);
  const [f, setF] = useState<Form>(() => formFrom(initial, others));
  const [baseline, setBaseline] = useState(() => snapshot(formFrom(initial, others)));
  const [saving, setSaving] = useState(false);
  const [message, setMessage] = useState<{ tone: "ok" | "error"; text: string } | null>(null);
  const [picker, setPicker] = useState<null | "featured" | "body">(null);
  const [, setTick] = useState(0);
  const editorRef = useRef<MarkdownEditorHandle>(null);
  const titleRef = useRef<HTMLTextAreaElement>(null);

  const set = <K extends keyof Form>(k: K, v: Form[K]) => setF((p) => ({ ...p, [k]: v }));
  const dirty = snapshot(f) !== baseline;
  const metaDescription = f.metaDescription || f.excerpt;
  const savedLive = saved ? isLive(saved) : false;

  // Grow the title field with its text (fallback for browsers without CSS field-sizing).
  useEffect(() => {
    const el = titleRef.current;
    if (!el) return;
    el.style.height = "auto";
    el.style.height = `${el.scrollHeight}px`;
  }, [f.title]);

  // Re-render "saved 2m ago" occasionally.
  useEffect(() => {
    const t = setInterval(() => setTick((n) => n + 1), 30_000);
    return () => clearInterval(t);
  }, []);

  // Warn before leaving with unsaved work.
  useEffect(() => {
    if (!dirty) return;
    const h = (e: BeforeUnloadEvent) => e.preventDefault();
    window.addEventListener("beforeunload", h);
    return () => window.removeEventListener("beforeunload", h);
  }, [dirty]);

  const save = useCallback(
    async (override?: Partial<Pick<Form, "status">>) => {
      const next = { ...f, ...override };
      setSaving(true);
      setMessage(null);
      try {
        const post = {
          id: id ?? undefined,
          lang: next.lang,
          // Pair with the chosen article (its key is reused or created), or clear the pairing.
          ...(next.translationOf ? { translationOf: Number(next.translationOf) } : { translationKey: "" }),
          title: next.title,
          slug: next.slug || slugify(next.title),
          excerpt: next.excerpt,
          metaDescription: next.metaDescription || next.excerpt,
          focusKeyword: next.focusKeyword,
          seoTitle: next.seoTitle,
          canonicalUrl: next.canonicalUrl,
          noindex: next.noindex,
          category: next.categories[0],
          categories: next.categories,
          tags: next.tagsText.split(",").map((t) => t.trim()).filter(Boolean),
          authorName: next.authorName,
          authorBio: next.authorBio,
          content: next.content,
          featuredImage: next.featuredImage,
          featuredImageAlt: next.featuredImageAlt,
          summary: next.summaryText.split("\n").map((s) => s.trim()).filter(Boolean),
          status: next.status,
          publishedAt: fromLocalInput(next.publishedAt),
          intent: next.intent,
          isPillar: next.isPillar,
          isHighlighted: next.isHighlighted,
          pillarId: next.isPillar ? null : next.pillarId || null,
        };
        const res = await cms<{ id: number }>("/api/cms/posts", { action: "save", post });
        const { post: fresh } = await cms<{ post: Article }>("/api/cms/posts", { action: "get", id: res.id });
        const form = formFrom(fresh, others);
        setSaved(fresh);
        setF(form);
        setBaseline(snapshot(form));
        setMessage({
          tone: "ok",
          text: fresh.status === "published" ? (savedLive ? "Updated. The live article shows it now." : "Published.") : fresh.status === "scheduled" ? `Scheduled for ${new Date(fresh.publishedAt!).toLocaleString("en-GB", { dateStyle: "medium", timeStyle: "short" })}.` : "Draft saved.",
        });
        if (!id) {
          setId(fresh.id);
          router.replace(`${STUDIO_PATH}/articles/${fresh.id}`);
        }
        router.refresh();
      } catch (e) {
        setMessage({ tone: "error", text: e instanceof Error ? e.message : "Save failed" });
      } finally {
        setSaving(false);
      }
    },
    [f, id, router, savedLive],
  );

  // ⌘S / Ctrl+S saves.
  useEffect(() => {
    const h = (e: KeyboardEvent) => {
      if ((e.metaKey || e.ctrlKey) && e.key.toLowerCase() === "s") {
        e.preventDefault();
        if (!saving) void save();
      }
    };
    window.addEventListener("keydown", h);
    return () => window.removeEventListener("keydown", h);
  }, [save, saving]);

  const primaryLabel =
    f.status === "draft" ? "Save draft" : f.status === "scheduled" ? (saved?.status === "scheduled" ? "Update schedule" : "Schedule") : saved?.status === "published" ? "Update" : "Publish";

  function toggleCategory(key: string, on: boolean) {
    const next = on ? [...f.categories, key] : f.categories.filter((c) => c !== key);
    set("categories", next.length ? next : [key]);
  }
  const makePrimary = (key: string) => set("categories", [key, ...f.categories.filter((c) => c !== key)]);

  const onInsertLink = (s: LinkSuggestion) => set("content", insertLink(f.content, s));
  const path = articleHref(f.slug || slugify(f.title) || "your-slug", f.lang);
  const translationChoices = others.filter((o) => o.lang !== f.lang);
  /** Switching language swaps the default byline text and drops a pairing that no longer fits. */
  function setLang(lang: BlogLang) {
    setF((p) => {
      if (p.lang === lang) return p;
      const old = DEFAULT_AUTHOR[p.lang];
      return {
        ...p,
        lang,
        translationOf: "",
        pillarId: "",
        authorName: p.authorName === old.name ? DEFAULT_AUTHOR[lang].name : p.authorName,
        authorBio: p.authorBio === old.bio ? DEFAULT_AUTHOR[lang].bio : p.authorBio,
      };
    });
  }
  const seoInput = useMemo(
    () => ({ title: f.seoTitle || f.title, summary: f.summaryText.split("\n").filter((s) => s.trim()), host, metaDescription, slug: f.slug || slugify(f.title), focusKeyword: f.focusKeyword, content: f.content, siteUrl: site.url, path }),
    [f.title, f.seoTitle, f.summaryText, host, metaDescription, f.slug, f.focusKeyword, f.content, path],
  );

  return (
    <div className="pb-16">
      {/* Action bar */}
      <div className="sticky top-14 z-20 -mx-4 -mt-6 mb-6 flex flex-wrap items-center justify-between gap-3 border-b border-line bg-bg/95 px-4 py-3 backdrop-blur-sm sm:-mx-8 sm:px-8 lg:top-16 lg:-mx-9 lg:-mt-7 lg:px-9">
        <div className="flex min-w-0 items-center gap-3">
          <a href={`${STUDIO_PATH}/articles`} className="inline-flex items-center gap-1 text-[0.8125rem] text-ink-2 hover:text-ink">
            <Icon name="chevronLeft" size={14} /> Articles
          </a>
          {saved ? <StatusTag status={saved.status} publishedAt={saved.publishedAt} /> : <Tag>New</Tag>}
          <span className="hidden truncate text-xs text-ink-3 sm:inline" aria-live="polite">
            {saving ? "Saving…" : dirty ? "Unsaved changes" : saved ? `Saved ${timeAgo(saved.updatedAt)}` : "Not saved yet"}
          </span>
        </div>
        <div className="flex items-center gap-2">
          {savedLive && saved && (
            <a href={articleHref(saved.slug, saved.lang)} target="_blank" rel="noopener" className={buttonCls("ghost")}>
              <Icon name="external" size={14} /> View
            </a>
          )}
          {saved?.status === "published" && (
            <button type="button" disabled={saving} onClick={() => save({ status: "draft" })} className={buttonCls("outline")}>
              Unpublish
            </button>
          )}
          <button type="button" disabled={saving || !f.title.trim()} onClick={() => save()} className={buttonCls("primary")} title="⌘S">
            {saving ? "Saving…" : primaryLabel}
          </button>
        </div>
      </div>

      {message && (
        <div role={message.tone === "error" ? "alert" : "status"} className={`st-note mb-5 ${message.tone === "error" ? "st-note--error" : "st-note--success"}`}>
          {message.text}
        </div>
      )}

      <div className="grid grid-cols-[minmax(0,1fr)] gap-6 xl:grid-cols-[minmax(0,1fr)_22rem]">
        {/* Main column */}
        <div className="min-w-0 space-y-5">
          <div>
            <label className="sr-only" htmlFor="title">
              Title
            </label>
            <textarea
              id="title"
              ref={titleRef}
              rows={1}
              value={f.title}
              onChange={(e) => {
                const v = e.target.value.replace(/\n/g, " ");
                setF((p) => ({ ...p, title: v, slug: p.slugEdited ? p.slug : slugify(v) }));
              }}
              placeholder="Article title"
              className="block w-full resize-none overflow-hidden bg-transparent font-display text-[2rem] leading-[1.12] text-ink outline-none placeholder:text-ink-3/60 sm:text-[2.5rem]"
            />
            <div className="mt-2 flex items-center gap-1 text-[0.8125rem] text-ink-3">
              <span>{journalPath(f.lang).replace(/\/$/, "")}/</span>
              <input
                value={f.slug}
                onChange={(e) => setF((p) => ({ ...p, slug: slugify(e.target.value), slugEdited: true }))}
                placeholder="slug"
                aria-label="Slug"
                className="min-w-0 flex-1 border-b border-dashed border-line-strong bg-transparent py-0.5 text-ink-2 outline-none focus:border-ink"
              />
              <span className={`tnum text-xs ${f.title.length > 60 ? "text-danger" : ""}`}>{f.title.length}/60</span>
            </div>
          </div>

          <MarkdownEditor ref={editorRef} value={f.content} lang={f.lang} onChange={(v) => set("content", v)} onPickImage={() => setPicker("body")} />

          <Panel title="Excerpt and summary" description="The excerpt shows on cards and as the meta description fallback. The summary is the “In short” box at the top of the article.">
            <label className="block">
              <span className="label">Excerpt</span>
              <textarea value={f.excerpt} onChange={(e) => set("excerpt", e.target.value)} rows={2} className={`${textareaCls} mt-1.5`} />
            </label>
            <label className="mt-4 block">
              <span className="label">Summary, one point per line</span>
              <textarea value={f.summaryText} onChange={(e) => set("summaryText", e.target.value)} rows={4} placeholder={"Static pages load in under a second\nThe CMS checks titles, descriptions and links\nEvery number on the page has a source"} className={`${textareaCls} mt-1.5`} />
            </label>
          </Panel>
        </div>

        {/* Sidebar */}
        <aside className="space-y-4">
          {BLOG_LANGS.length > 1 && (
            <Panel title="Language" description="Each language has its own blog address. Pair a post with its translation to link the two (hreflang and the language switch).">
              <label className="block">
                <span className="sr-only">Language</span>
                <select value={f.lang} onChange={(e) => setLang(e.target.value)} className={selectCls}>
                  {BLOG_LANGS.map((l) => (
                    <option key={l} value={l}>
                      {langName(l)}
                    </option>
                  ))}
                </select>
              </label>
              {saved && saved.lang !== f.lang && <p className="mt-2 text-xs text-danger">Changing the language moves the post to {journalPath(f.lang)}.</p>}
              <label className="mt-4 block">
                <span className="label">Translation of</span>
                <select value={f.translationOf} onChange={(e) => set("translationOf", e.target.value)} className={`${selectCls} mt-1.5`}>
                  <option value="">None</option>
                  {translationChoices.map((o) => (
                    <option key={o.id} value={o.id}>
                      {o.title} ({o.lang.toUpperCase()})
                    </option>
                  ))}
                </select>
              </label>
            </Panel>
          )}

          <Panel title="Publish">
            <div role="radiogroup" aria-label="Status" className="st-seg w-full">
              {(["draft", "published", "scheduled"] as ArticleStatus[]).map((s) => (
                <button
                  key={s}
                  type="button"
                  role="radio"
                  aria-checked={f.status === s}
                  onClick={() => set("status", s)}
                >
                  {s === "draft" ? "Draft" : s === "published" ? "Publish" : "Schedule"}
                </button>
              ))}
            </div>
            {f.status !== "draft" && (
              <label className="mt-4 block">
                <span className="label">{f.status === "scheduled" ? "Goes live at" : "Publish date"}</span>
                <input type="datetime-local" value={f.publishedAt} onChange={(e) => set("publishedAt", e.target.value)} required={f.status === "scheduled"} className={`${inputCls} tnum mt-1.5`} />
                <span className="mt-1 block text-xs text-ink-3">
                  {f.status === "scheduled" ? "The article turns public on its own at this time." : "Leave empty to use the moment you publish. Set an earlier date to backdate."}
                </span>
              </label>
            )}
            <p className="mt-4 text-xs text-ink-3">Every save keeps a backup of the previous version.</p>
          </Panel>

          <Panel title="Category" description="Tick all that apply. The primary one sets the URL breadcrumb and badge.">
            <ul className="space-y-0.5">
              {CATEGORIES.map((c) => {
                const checked = f.categories.includes(c.key);
                const primary = f.categories[0] === c.key;
                return (
                  <li key={c.key} className="flex items-center gap-2 rounded-sm px-1.5 py-1 hover:bg-sunken">
                    <input id={`cat-${c.key}`} type="checkbox" checked={checked} onChange={(e) => toggleCategory(c.key, e.target.checked)} className={checkboxCls} />
                    <label htmlFor={`cat-${c.key}`} className={`flex-1 text-[0.8125rem] ${checked ? "text-ink" : "text-ink-2"}`}>
                      {categoryLabel(c.key, f.lang)}
                    </label>
                    {checked && (primary ? <Tag solid>Primary</Tag> : <button type="button" onClick={() => makePrimary(c.key)} className="text-xs text-accent hover:underline">Make primary</button>)}
                  </li>
                );
              })}
            </ul>
            <label className="mt-4 block">
              <span className="label">Tags, comma separated</span>
              <input value={f.tagsText} onChange={(e) => set("tagsText", e.target.value)} placeholder={"astro, performance, cms"} className={`${inputCls} mt-1.5`} />
            </label>
          </Panel>

          <Panel title="Featured image">
            {f.featuredImage ? (
              <div className="relative overflow-hidden rounded-sm bg-sunken">
                {/* eslint-disable-next-line @next/next/no-img-element */}
                <img src={f.featuredImage} alt={f.featuredImageAlt || "Featured image preview"} className="aspect-[16/9] w-full object-cover" />
                <button type="button" onClick={() => set("featuredImage", "")} aria-label="Remove featured image" className="absolute right-2 top-2 grid size-8 place-items-center rounded-sm bg-raised text-ink-2 hover:text-danger">
                  <Icon name="close" size={14} />
                </button>
              </div>
            ) : (
              <button type="button" onClick={() => setPicker("featured")} className="flex aspect-[16/9] w-full flex-col items-center justify-center gap-2 rounded-sm border border-dashed border-line-strong text-[0.8125rem] text-ink-2 hover:border-ink hover:text-ink">
                <Icon name="upload" size={18} />
                Upload or choose from library
              </button>
            )}
            {f.featuredImage && (
              <button type="button" onClick={() => setPicker("featured")} className={`${buttonCls("outline", "sm")} mt-2 w-full`}>
                Replace
              </button>
            )}
            <label className="mt-3 block">
              <span className="label">Alt text</span>
              <input value={f.featuredImageAlt} onChange={(e) => set("featuredImageAlt", e.target.value)} placeholder="Describe the image" className={`${inputCls} mt-1.5`} />
            </label>
            <details className="mt-3 text-xs text-ink-3">
              <summary className="cursor-pointer hover:text-ink">Use an image URL instead</summary>
              <input value={f.featuredImage} onChange={(e) => set("featuredImage", e.target.value)} placeholder="/media/… or https://…" className={`${inputCls} mt-2`} />
            </details>
          </Panel>

          <Panel title="SEO">
            <label className="block">
              <span className="label">Focus keyword</span>
              <input value={f.focusKeyword} onChange={(e) => set("focusKeyword", e.target.value)} placeholder={"fast content website"} className={`${inputCls} mt-1.5`} />
            </label>
            <label className="mt-4 block">
              <span className="label flex justify-between">
                <span>Meta description</span>
                <span className={`tnum ${metaDescription.length > 160 ? "text-danger" : ""}`}>{metaDescription.length}/160</span>
              </span>
              <textarea value={f.metaDescription} onChange={(e) => set("metaDescription", e.target.value)} rows={3} placeholder={f.excerpt || "Falls back to the excerpt"} className={`${textareaCls} mt-1.5`} />
            </label>
            <label className="mt-4 block">
              <span className="label flex justify-between">
                <span>Search title</span>
                <span className={`tnum ${(f.seoTitle || f.title).length > 60 ? "text-danger" : ""}`}>{(f.seoTitle || f.title).length}/60</span>
              </span>
              <input value={f.seoTitle} onChange={(e) => set("seoTitle", e.target.value)} placeholder={f.title || "Same as the article title"} className={`${inputCls} mt-1.5`} />
            </label>
            <div className="mt-5 border-t border-line pt-5">
              <SeoPanel {...seoInput} />
            </div>
            <details className="mt-5 border-t border-line pt-4 text-[0.8125rem]" open={f.noindex || !!f.canonicalUrl}>
              <summary className="cursor-pointer font-semibold text-ink-2 hover:text-ink">Advanced</summary>
              <label className="mt-3 flex items-start gap-2">
                <input type="checkbox" checked={f.noindex} onChange={(e) => set("noindex", e.target.checked)} className={`${checkboxCls} mt-0.5`} />
                <span className="text-ink">
                  Hide from search engines
                  <span className="block text-xs text-ink-3">People with the link can still read it. It leaves the sitemap.</span>
                </span>
              </label>
              <label className="mt-4 block">
                <span className="label">Original page (canonical)</span>
                <input type="url" value={f.canonicalUrl} onChange={(e) => set("canonicalUrl", e.target.value)} placeholder="Only if this text was first published elsewhere" className={`${inputCls} mt-1.5`} />
              </label>
            </details>
          </Panel>

          <Panel title="Link Genius" description="Unlinked mentions of pages and posts in the post's language.">
            <LinkGeniusPanel content={f.content} index={linkIndexes[f.lang] ?? []} host={host} onInsert={onInsertLink} />
          </Panel>

          <Panel title="Content strategy">
            <label className="block">
              <span className="label">Search intent</span>
              <select value={f.intent} onChange={(e) => set("intent", e.target.value as Intent)} className={`${selectCls} mt-1.5`}>
                {INTENTS.map((k) => (
                  <option key={k} value={k}>
                    {INTENT_LABELS[k]}
                  </option>
                ))}
              </select>
            </label>
            <label className="mt-4 flex items-start gap-2">
              <input type="checkbox" checked={f.isPillar} onChange={(e) => set("isPillar", e.target.checked)} className={`${checkboxCls} mt-0.5`} />
              <span className="text-[0.8125rem] text-ink">
                This is a pillar article
                <span className="block text-xs text-ink-3">Pillars are suggested first by Link Genius and to agents, and anchor clusters in the Visualizer.</span>
              </span>
            </label>
            <label className="mt-3 flex items-start gap-2">
              <input type="checkbox" checked={f.isHighlighted} onChange={(e) => set("isHighlighted", e.target.checked)} className={`${checkboxCls} mt-0.5`} />
              <span className="text-[0.8125rem] text-ink">
                Editor&rsquo;s pick
                <span className="block text-xs text-ink-3">Featured on the blog page and beside other articles.</span>
              </span>
            </label>
            {!f.isPillar && (
              <label className="mt-4 block">
                <span className="label">Belongs to pillar</span>
                <select value={f.pillarId} onChange={(e) => set("pillarId", e.target.value)} className={`${selectCls} mt-1.5`}>
                  <option value="">None (automatic)</option>
                  {pillars.filter((p) => p.lang === f.lang).map((p) => (
                    <option key={p.id} value={p.id}>
                      {p.title}
                    </option>
                  ))}
                </select>
              </label>
            )}
          </Panel>

          <Panel title="Author">
            <label className="block">
              <span className="label">Name</span>
              <input value={f.authorName} onChange={(e) => set("authorName", e.target.value)} className={`${inputCls} mt-1.5`} />
            </label>
            <label className="mt-4 block">
              <span className="label">Bio</span>
              <textarea value={f.authorBio} onChange={(e) => set("authorBio", e.target.value)} rows={3} className={`${textareaCls} mt-1.5`} />
            </label>
          </Panel>
        </aside>
      </div>

      <MediaPicker
        open={picker !== null}
        onClose={() => setPicker(null)}
        onSelect={(item) => {
          if (picker === "featured") setF((p) => ({ ...p, featuredImage: item.url, featuredImageAlt: p.featuredImageAlt || item.alt }));
          else editorRef.current?.insertAtCursor(`![${item.alt || "Describe the image"}](${item.url} "Optional caption")`);
          setPicker(null);
        }}
      />
    </div>
  );
}
