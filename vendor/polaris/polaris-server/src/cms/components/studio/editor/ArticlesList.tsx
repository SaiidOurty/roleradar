"use client";

import { useRouter } from "@cms/studio/nav";
import { useMemo, useState } from "react";
import { CATEGORIES, INTENT_SHORT, STUDIO_PATH, articleHref, categoryLabel, BLOG_LANGS, langName } from "@cms/journal/config";
import { isLive, type ArticleSummary } from "@cms/journal/types";
import { cms } from "@cms/studio/client";
import { Icon } from "../icons";
import { Empty, SeoScore, StatusTag, Tag, buttonCls, fmtDate, inputCls, selectCls } from "../ui";

type StatusFilter = "all" | "published" | "scheduled" | "draft";
type Sort = "recent" | "oldest" | "title" | "status" | "seo";

const STATUS_FILTERS: { key: StatusFilter; label: string }[] = [
  { key: "all", label: "All" },
  { key: "published", label: "Live" },
  { key: "scheduled", label: "Scheduled" },
  { key: "draft", label: "Drafts" },
];

export function ArticlesList({ articles, initialStatus }: { articles: ArticleSummary[]; initialStatus?: string | undefined }) {
  const router = useRouter();
  const [q, setQ] = useState("");
  const [status, setStatus] = useState<StatusFilter>((STATUS_FILTERS.some((f) => f.key === initialStatus) ? initialStatus : "all") as StatusFilter);
  const [category, setCategory] = useState("");
  const [langFilter, setLangFilter] = useState("");
  const [sort, setSort] = useState<Sort>("recent");
  const [confirming, setConfirming] = useState<number | null>(null);
  const [busy, setBusy] = useState<number | null>(null);
  const [error, setError] = useState("");

  const counts = useMemo(() => {
    const c = { all: articles.length, published: 0, scheduled: 0, draft: 0 };
    for (const a of articles) {
      if (isLive(a)) c.published++;
      else if (a.status === "scheduled") c.scheduled++;
      else c.draft++;
    }
    return c;
  }, [articles]);

  const rows = useMemo(() => {
    const needle = q.trim().toLowerCase();
    const t = (a: ArticleSummary) => Date.parse(a.updatedAt);
    return articles
      .filter((a) => !needle || a.title.toLowerCase().includes(needle) || a.slug.includes(needle) || a.tags.some((x) => x.toLowerCase().includes(needle)))
      .filter((a) => {
        if (status === "all") return true;
        if (status === "published") return isLive(a);
        if (status === "scheduled") return a.status === "scheduled" && !isLive(a);
        return a.status === "draft";
      })
      .filter((a) => !category || a.categories.includes(category))
      .filter((a) => !langFilter || a.lang === langFilter)
      .sort((a, b) => {
        switch (sort) {
          case "oldest":
            return t(a) - t(b);
          case "title":
            return a.title.localeCompare(b.title);
          case "status":
            return a.status.localeCompare(b.status) || t(b) - t(a);
          case "seo":
            return a.seoScore - b.seoScore;
          default:
            return t(b) - t(a);
        }
      });
  }, [articles, q, status, category, langFilter, sort]);

  async function remove(a: ArticleSummary) {
    setBusy(a.id);
    setError("");
    try {
      await cms("/api/cms/posts", { action: "delete", id: a.id });
      setConfirming(null);
      router.refresh();
    } catch (e) {
      setError(e instanceof Error ? e.message : "Delete failed");
    } finally {
      setBusy(null);
    }
  }

  if (!articles.length) {
    return (
      <Empty title="No articles yet" action={<a href={`${STUDIO_PATH}/articles/new`} className={buttonCls("primary")}>Write the first one</a>}>
        Reviews, news, comparisons and guides are all articles. Pick the category in the editor.
      </Empty>
    );
  }

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center gap-3">
        <div role="group" aria-label="Status" className="st-seg">
          {STATUS_FILTERS.map((f) => (
            <button
              key={f.key}
              type="button"
              aria-pressed={status === f.key}
              onClick={() => setStatus(f.key)}
            >
              {f.label} <span className="tnum opacity-60">{counts[f.key]}</span>
            </button>
          ))}
        </div>
        <label className="relative min-w-[14rem] flex-1">
          <span className="sr-only">Search articles</span>
          <Icon name="search" className="pointer-events-none absolute left-3 top-1/2 -translate-y-1/2 text-ink-3" />
          <input value={q} onChange={(e) => setQ(e.target.value)} placeholder="Search title, slug or tag" className={`${inputCls} pl-10`} />
        </label>
        <select aria-label="Category" value={category} onChange={(e) => setCategory(e.target.value)} className={`${selectCls} w-auto min-w-[10rem]`}>
          <option value="">All categories</option>
          {CATEGORIES.map((c) => (
            <option key={c.key} value={c.key}>
              {categoryLabel(c.key)}
            </option>
          ))}
        </select>
        {BLOG_LANGS.length > 1 && (
          <select aria-label="Language" value={langFilter} onChange={(e) => setLangFilter(e.target.value)} className={`${selectCls} w-auto min-w-[8rem]`}>
            <option value="">All languages</option>
            {BLOG_LANGS.map((l) => (
              <option key={l} value={l}>
                {langName(l)}
              </option>
            ))}
          </select>
        )}
        <select aria-label="Sort" value={sort} onChange={(e) => setSort(e.target.value as Sort)} className={`${selectCls} w-auto min-w-[10rem]`}>
          <option value="recent">Most recent</option>
          <option value="oldest">Oldest</option>
          <option value="title">Title A to Z</option>
          <option value="status">Status</option>
          <option value="seo">SEO score, worst first</option>
        </select>
      </div>

      {error && <p role="alert" className="text-sm text-danger">{error}</p>}

      {rows.length === 0 ? (
        <p className="rounded-md border border-line py-10 text-center text-sm text-ink-3">No articles match these filters.</p>
      ) : (
        <div className="overflow-hidden st-card">
          <table className="w-full text-sm">
            <thead className="hidden lg:table-header-group">
              <tr className="border-b border-line">
                <th className="label w-16 px-4 py-2.5 text-left font-medium">SEO</th>
                <th className="label px-2 py-2.5 text-left font-medium">Article</th>
                <th className="label px-2 py-2.5 text-left font-medium">Status</th>
                <th className="label px-2 py-2.5 text-left font-medium">Category</th>
                <th className="label px-2 py-2.5 text-right font-medium">Updated</th>
                <th className="label w-44 px-4 py-2.5 text-right font-medium">
                  <span className="sr-only">Actions</span>
                </th>
              </tr>
            </thead>
            <tbody className="divide-y divide-line">
              {rows.map((a) => (
                <tr key={a.id} className="grid grid-cols-[auto_1fr] gap-x-3 px-4 py-3 hover:bg-sunken lg:table-row lg:p-0">
                  <td className="row-span-3 lg:px-4 lg:py-3">
                    <SeoScore score={a.seoScore} size="sm" />
                  </td>
                  <td className="min-w-0 lg:px-2 lg:py-3">
                    <a href={`${STUDIO_PATH}/articles/${a.id}`} className="block truncate font-medium text-ink hover:underline">
                      {a.title}
                    </a>
                    <span className="mt-0.5 flex flex-wrap items-center gap-1.5 text-xs text-ink-3">
                      <Tag>{a.lang.toUpperCase()}</Tag>
                      <span className="truncate">{articleHref(a.slug, a.lang)}</span>
                      {a.translationKey && <Tag icon="link">Translated</Tag>}
                      {a.isPillar && <Tag icon="star">Pillar</Tag>}
                      {a.isHighlighted && <Tag icon="pin">Pick</Tag>}
                      <Tag>{INTENT_SHORT[a.intent]}</Tag>
                    </span>
                  </td>
                  <td className="mt-1.5 lg:mt-0 lg:px-2 lg:py-3">
                    <StatusTag status={a.status} publishedAt={a.publishedAt} />
                  </td>
                  <td className="hidden text-ink-2 lg:table-cell lg:px-2 lg:py-3">{categoryLabel(a.category, a.lang)}</td>
                  <td className="tnum hidden text-right text-xs text-ink-3 lg:table-cell lg:px-2 lg:py-3">{fmtDate(a.updatedAt)}</td>
                  <td className="col-start-2 mt-2 lg:mt-0 lg:px-4 lg:py-3">
                    <div className="flex items-center gap-1.5 lg:justify-end">
                      {confirming === a.id ? (
                        <>
                          <span className="mr-1 text-xs text-ink-2">Delete?</span>
                          <button type="button" disabled={busy === a.id} onClick={() => remove(a)} className={buttonCls("danger", "sm")}>
                            {busy === a.id ? "Deleting…" : "Delete"}
                          </button>
                          <button type="button" onClick={() => setConfirming(null)} className={buttonCls("ghost", "sm")}>
                            Cancel
                          </button>
                        </>
                      ) : (
                        <>
                          {isLive(a) && (
                            <a href={articleHref(a.slug, a.lang)} target="_blank" rel="noopener" className={buttonCls("ghost", "sm")} aria-label={`View ${a.title}`}>
                              <Icon name="external" size={14} />
                            </a>
                          )}
                          <a href={`${STUDIO_PATH}/articles/${a.id}`} className={buttonCls("outline", "sm")}>
                            Edit
                          </a>
                          <button type="button" onClick={() => setConfirming(a.id)} className={buttonCls("ghost", "sm")} aria-label={`Delete ${a.title}`}>
                            <Icon name="trash" size={14} />
                          </button>
                        </>
                      )}
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      <p className="text-xs text-ink-3">Deleting keeps a pre-delete backup, so nothing is lost for good.</p>
    </div>
  );
}
