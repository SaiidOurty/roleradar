"use client";

import { useMemo, useState } from "react";
import { STUDIO_PATH } from "@cms/journal/config";
import { type AuditedLink, type DuplicateLink } from "@cms/journal/link-audit";
import type { ArticleStatus } from "@cms/journal/types";
import { Icon } from "../icons";
import { Empty, Stat, StatusTag, Tag, buttonCls } from "../ui";
import { Chip, SearchField, Segmented, selectInlineCls } from "./shared";
import { TypeIcon } from "./LinkGenius";
import { ToolIcon } from "./tool-icons";

export interface LinkSource {
  id: number;
  title: string;
  url: string;
  live: boolean;
  anchor: string;
}

export interface AuditRow {
  id: number;
  title: string;
  url: string;
  status: ArticleStatus;
  publishedAt: string | null;
  live: boolean;
  internal: number;
  external: number;
  duplicates: DuplicateLink[];
  /** `target`: internal link points at a live page (ok), a not-yet-live article (draft) or nothing we know (missing). */
  links: (AuditedLink & { dup: boolean; target: "ok" | "draft" | "missing" })[];
  inbound: LinkSource[];
}

export interface TargetRow {
  title: string;
  url: string;
  type: "Stitch" | "Hub" | "Tool";
  meta: string;
  inbound: LinkSource[];
}

type View = "outbound" | "inbound" | "targets";
type StatusFilter = "all" | "published" | "drafts";
type Sort = "most" | "fewest" | "title";

export function LinkManager({ rows, targets }: { rows: AuditRow[]; targets: TargetRow[] }) {
  const [view, setViewRaw] = useState<View>("outbound");
  const [status, setStatus] = useState<StatusFilter>("all");
  const [sort, setSort] = useState<Sort>("most");
  const [q, setQRaw] = useState("");
  const [open, setOpen] = useState<string | null>(null);

  const setView = (v: View) => {
    setViewRaw(v);
    setOpen(null);
  };
  const setQ = (v: string) => {
    setQRaw(v);
    setOpen(null);
  };

  const keepSource = (s: { live: boolean }) => status === "all" || (status === "published" ? s.live : !s.live);
  const scoped = useMemo(() => rows.filter(keepSource), [rows, status]); // eslint-disable-line react-hooks/exhaustive-deps

  const stats = useMemo(
    () => ({
      internal: scoped.reduce((s, r) => s + r.internal, 0),
      external: scoped.reduce((s, r) => s + r.external, 0),
      dupPages: scoped.filter((r) => r.duplicates.length).length,
      orphans: scoped.filter((r) => !r.inbound.length).length,
    }),
    [scoped],
  );

  const needle = q.trim().toLowerCase();
  const match = (t: { title: string; url: string }) => !needle || t.title.toLowerCase().includes(needle) || t.url.toLowerCase().includes(needle);

  const articleList = useMemo(() => {
    const metric = (r: AuditRow) => (view === "outbound" ? r.internal + r.external : r.inbound.length);
    return scoped
      .filter(match)
      .sort((a, b) => (sort === "title" ? a.title.localeCompare(b.title) : sort === "most" ? metric(b) - metric(a) : metric(a) - metric(b)) || a.title.localeCompare(b.title));
  }, [scoped, needle, sort, view]); // eslint-disable-line react-hooks/exhaustive-deps

  const targetList = useMemo(() => {
    const withScoped = targets.map((t) => ({ ...t, inbound: t.inbound.filter(keepSource) })).filter((t) => t.inbound.length);
    return withScoped
      .filter(match)
      .sort((a, b) => (sort === "title" ? a.title.localeCompare(b.title) : sort === "most" ? b.inbound.length - a.inbound.length : a.inbound.length - b.inbound.length) || a.title.localeCompare(b.title));
  }, [targets, status, needle, sort]); // eslint-disable-line react-hooks/exhaustive-deps

  const count = view === "targets" ? targetList.length : articleList.length;

  return (
    <div className="space-y-5">
      <div className="st-nums">
        <Stat label="Internal (out)" value={stats.internal} />
        <Stat label="External (out)" value={stats.external} />
        <Stat label="Pages with duplicates" value={stats.dupPages} tone={stats.dupPages ? "warn" : scoped.length ? "good" : "neutral"} />
        <Stat label="Orphan articles" value={stats.orphans} tone={stats.orphans ? "warn" : scoped.length ? "good" : "neutral"} hint="no links from other articles" />
      </div>

      <div className="flex flex-col gap-3 lg:flex-row lg:items-center lg:justify-between">
        <Segmented
          label="View"
          value={view}
          onChange={setView}
          options={[
            { value: "outbound", label: "Outbound" },
            { value: "inbound", label: "Inbound" },
            { value: "targets", label: `Site pages (${targets.length})` },
          ]}
        />
        <div className="flex flex-wrap items-center gap-2">
          <div className="flex gap-1.5" role="group" aria-label="Article status">
            {(["all", "published", "drafts"] as const).map((s) => (
              <Chip key={s} active={status === s} onClick={() => setStatus(s)}>
                {s === "all" ? "All" : s === "published" ? "Published" : "Drafts"}
              </Chip>
            ))}
          </div>
          <label className="sr-only" htmlFor="lm-sort">
            Sort
          </label>
          <select id="lm-sort" value={sort} onChange={(e) => setSort(e.target.value as Sort)} className={`${selectInlineCls} py-1.5`}>
            <option value="most">Most links</option>
            <option value="fewest">Fewest links</option>
            <option value="title">Title A–Z</option>
          </select>
        </div>
      </div>

      <div className="flex flex-wrap items-center gap-3">
        <SearchField value={q} onChange={setQ} placeholder="Search title or URL…" className="w-full sm:w-80" />
        {needle && (
          <span className="tnum text-xs text-ink-3" aria-live="polite">
            {count} result{count === 1 ? "" : "s"}
          </span>
        )}
      </div>

      {view === "targets" && (
        <p className="text-xs leading-relaxed text-ink-3">
          Pages and blog listings are part of the site, not posts, so they can never be orphans; this list shows which ones posts already point readers to.
        </p>
      )}

      {count === 0 ? (
        <Empty title={rows.length ? "Nothing matches" : "No articles yet"}>
          {rows.length ? "Try another search or status." : view === "targets" ? "" : "Write an article and its links show up here."}
        </Empty>
      ) : (
        <ul className="divide-y divide-line overflow-hidden st-card">
          {view === "targets"
            ? targetList.map((t) => (
                <Row
                  key={t.url}
                  open={open === t.url}
                  onToggle={() => setOpen(open === t.url ? null : t.url)}
                  head={
                    <>
                      <span className="flex w-20 shrink-0 items-center gap-1.5 text-xs text-ink-3">
                        <TypeIcon type={t.type} size={13} />
                        {t.type}
                      </span>
                      <span className="min-w-0 flex-1">
                        <span className="block truncate text-sm font-medium text-ink">{t.title}</span>
                        <span className="block truncate text-xs text-ink-3">{t.meta}</span>
                      </span>
                      <Count n={t.inbound.length} label="inbound" />
                    </>
                  }
                >
                  <Sources sources={t.inbound} empty="" />
                  <Footer url={t.url} />
                </Row>
              ))
            : articleList.map((r) => {
                const k = String(r.id);
                return (
                  <Row
                    key={k}
                    open={open === k}
                    onToggle={() => setOpen(open === k ? null : k)}
                    head={
                      <>
                        <span className="hidden w-36 shrink-0 sm:block">
                          <StatusTag status={r.status} publishedAt={r.publishedAt} />
                        </span>
                        <span className="min-w-0 flex-1">
                          <span className="flex flex-wrap items-center gap-x-2 gap-y-1">
                            <span className="min-w-0 truncate text-sm font-medium text-ink">{r.title}</span>
                            {view === "outbound" && r.duplicates.length > 0 && (
                              <Tag icon="warning">
                                {r.duplicates.length} duplicate{r.duplicates.length === 1 ? "" : "s"}
                              </Tag>
                            )}
                            {view === "inbound" && !r.inbound.length && <Tag icon="warning">Orphan</Tag>}
                          </span>
                          <span className="block truncate font-mono text-[0.72rem] text-ink-3">{r.url}</span>
                        </span>
                        {view === "outbound" ? (
                          <span className="tnum flex shrink-0 gap-3 text-right text-xs text-ink-3">
                            <span>
                              <span className="font-display text-base text-ink">{r.internal}</span> int
                            </span>
                            <span>
                              <span className="font-display text-base text-ink">{r.external}</span> ext
                            </span>
                          </span>
                        ) : (
                          <Count n={r.inbound.length} label="inbound" />
                        )}
                      </>
                    }
                  >
                    {view === "outbound" ? (
                      <div className="space-y-3">
                        {r.duplicates.length > 0 && (
                          <div className="rounded-sm border border-ink px-3 py-2.5">
                            <p className="mb-1.5 flex items-center gap-1.5 text-xs font-medium text-ink">
                              <Icon name="warning" size={13} /> Repeated links
                            </p>
                            <ul className="space-y-0.5">
                              {r.duplicates.map((d) => (
                                <li key={d.url} className="flex items-baseline gap-2 text-xs text-ink-2">
                                  <span className="min-w-0 truncate font-mono">{d.url}</span>
                                  <span className="tnum shrink-0 font-medium text-ink">×{d.count}</span>
                                </li>
                              ))}
                            </ul>
                          </div>
                        )}
                        {r.links.length ? (
                          <ul className="space-y-1.5">
                            {r.links.map((l, i) => {
                              const dup = l.dup;
                              return (
                                <li key={i} className="flex flex-wrap items-center gap-x-2 gap-y-1 text-xs">
                                  <Tag solid={l.type === "internal"}>{l.type === "internal" ? "INT" : "EXT"}</Tag>
                                  {l.rel && <Tag>{l.rel}</Tag>}
                                  {l.target === "draft" && <Tag icon="warning">Not live yet</Tag>}
                                  {l.target === "missing" && (
                                    <Tag tone="danger" icon="warning">
                                      No such page
                                    </Tag>
                                  )}
                                  <span className="min-w-0 max-w-full truncate text-ink">{l.anchor}</span>
                                  <ToolIcon name="arrowRight" size={12} className="text-ink-3" />
                                  <span className={`flex min-w-0 max-w-full items-center gap-1 font-mono ${dup ? "font-medium text-ink" : "text-ink-3"}`}>
                                    {dup && <Icon name="warning" size={11} />}
                                    <span className="truncate">{l.url}</span>
                                  </span>
                                </li>
                              );
                            })}
                          </ul>
                        ) : (
                          <p className="text-sm text-ink-3">No outgoing links.</p>
                        )}
                      </div>
                    ) : (
                      <Sources sources={r.inbound} empty="No articles link here. Add internal links to this article from related ones to fix the orphan." />
                    )}
                    <Footer url={r.url} editId={r.id} live={r.live} />
                  </Row>
                );
              })}
        </ul>
      )}
    </div>
  );
}

function Row({ open, onToggle, head, children }: { open: boolean; onToggle: () => void; head: React.ReactNode; children: React.ReactNode }) {
  return (
    <li>
      <button type="button" aria-expanded={open} onClick={onToggle} className={`flex w-full items-center gap-3 px-4 py-3 text-left transition-colors hover:bg-sunken ${open ? "bg-sunken" : ""}`}>
        {head}
        <Icon name="chevronDown" size={15} className={`text-ink-3 transition-transform ${open ? "rotate-180" : ""}`} />
      </button>
      {open && <div className="border-t border-line px-4 py-4 sm:pl-8">{children}</div>}
    </li>
  );
}

function Count({ n, label }: { n: number; label: string }) {
  return (
    <span className="tnum shrink-0 text-right text-xs text-ink-3">
      <span className="font-display text-base text-ink">{n}</span> {label}
    </span>
  );
}

function Sources({ sources, empty }: { sources: LinkSource[]; empty: string }) {
  if (!sources.length) return <p className="text-sm text-ink-3">{empty}</p>;
  return (
    <ul className="space-y-2">
      {sources.map((s, i) => (
        <li key={`${s.id}-${i}`} className="flex flex-wrap items-center gap-x-2 gap-y-1 text-sm">
          {!s.live && <Tag>Draft</Tag>}
          <a href={`${STUDIO_PATH}/articles/${s.id}`} className="min-w-0 truncate font-medium text-ink underline-offset-4 hover:underline">
            {s.title}
          </a>
          <span className="rounded-sm bg-sunken px-1.5 py-0.5 text-xs text-ink-2">&ldquo;{s.anchor}&rdquo;</span>
          <a href={s.url} target="_blank" rel="noopener" className="inline-flex items-center gap-1 font-mono text-[0.72rem] text-ink-3 hover:text-ink">
            {s.url}
            <Icon name="external" size={11} />
          </a>
        </li>
      ))}
    </ul>
  );
}

function Footer({ url, editId, live = true }: { url: string; editId?: number; live?: boolean }) {
  return (
    <div className="mt-4 flex flex-wrap gap-2 border-t border-line pt-3">
      {live && (
        <a href={url} target="_blank" rel="noopener" className={buttonCls("outline", "sm")}>
          <Icon name="external" size={13} /> View page
        </a>
      )}
      {editId != null && (
        <a href={`${STUDIO_PATH}/articles/${editId}`} className={buttonCls("ghost", "sm")}>
          <Icon name="articles" size={13} /> Edit article
        </a>
      )}
    </div>
  );
}
