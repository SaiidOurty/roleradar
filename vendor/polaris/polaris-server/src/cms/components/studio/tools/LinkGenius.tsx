"use client";

import { useMemo, useState } from "react";
import { Icon } from "../icons";
import { Empty, Tag } from "../ui";
import { Chip, SearchField, useCopy } from "./shared";
import { ToolIcon } from "./tool-icons";

export type LinkRowType = "Article" | "Hub" | "Stitch" | "Tool";
export interface LinkRow {
  title: string;
  url: string;
  type: LinkRowType;
  keywords: string[];
  isPillar?: boolean;
  meta?: string;
}

const TYPES: LinkRowType[] = ["Article", "Stitch", "Hub", "Tool"];
const PLURAL: Record<LinkRowType, string> = { Article: "Posts", Stitch: "Case studies", Hub: "Pages", Tool: "Blog listings" };

export function TypeIcon({ type, size = 15 }: { type: LinkRowType | "Page" | "Category"; size?: number }) {
  if (type === "Article") return <Icon name="articles" size={size} />;
  if (type === "Stitch") return <Icon name="star" size={size} />;
  if (type === "Hub") return <Icon name="zone" size={size} />;
  if (type === "Tool") return <Icon name="tool" size={size} />;
  if (type === "Category") return <ToolIcon name="folder" size={size} />;
  return <ToolIcon name="page" size={size} />;
}

export function LinkGenius({ rows }: { rows: LinkRow[] }) {
  const [q, setQ] = useState("");
  const [type, setType] = useState<LinkRowType | "all">("all");
  const { copied, copy } = useCopy();

  const counts = useMemo(() => Object.fromEntries(TYPES.map((t) => [t, rows.filter((r) => r.type === t).length])) as Record<LinkRowType, number>, [rows]);

  const visible = useMemo(() => {
    const needle = q.trim().toLowerCase();
    return rows.filter(
      (r) =>
        (type === "all" || r.type === type) &&
        (!needle ||
          r.title.toLowerCase().includes(needle) ||
          r.url.toLowerCase().includes(needle) ||
          (r.meta ?? "").toLowerCase().includes(needle) ||
          r.keywords.some((k) => k.toLowerCase().includes(needle))),
    );
  }, [rows, q, type]);

  return (
    <div className="space-y-4">
      <div className="flex flex-col gap-3 md:flex-row md:items-center md:justify-between">
        <SearchField value={q} onChange={setQ} placeholder="Search titles, URLs, houses or keywords…" className="md:w-96" />
        <div className="flex flex-wrap gap-1.5" role="group" aria-label="Filter by type">
          <Chip active={type === "all"} onClick={() => setType("all")} count={rows.length}>
            All
          </Chip>
          {TYPES.map((t) => (
            <Chip key={t} active={type === t} onClick={() => setType(type === t ? "all" : t)} count={counts[t]}>
              {PLURAL[t]}
            </Chip>
          ))}
        </div>
      </div>

      <p className="text-xs text-ink-3" aria-live="polite">
        {q || type !== "all" ? `${visible.length} of ${rows.length} pages` : `${rows.length} pages`} · click a row to copy its Markdown link
      </p>

      {!visible.length ? (
        <Empty title="Nothing matches">Try a shorter search or another type.</Empty>
      ) : (
        <ul className="divide-y divide-line overflow-hidden st-card">
          {visible.map((r) => {
            const md = `[${r.title}](${r.url})`;
            const isCopied = copied === r.url;
            return (
              <li key={r.url}>
                <button
                  type="button"
                  onClick={() => void copy(md, r.url)}
                  className="group flex w-full items-center gap-3 px-4 py-2.5 text-left transition-colors hover:bg-sunken"
                  title={`Copy ${md}`}
                >
                  <span className="grid size-8 shrink-0 place-items-center rounded-sm border border-line text-ink-3">
                    <TypeIcon type={r.type} />
                  </span>
                  <span className="min-w-0 flex-1">
                    <span className="flex items-center gap-2">
                      <span className="truncate text-sm font-medium text-ink">{r.title}</span>
                      {r.isPillar && (
                        <Tag solid icon="star">
                          Pillar
                        </Tag>
                      )}
                    </span>
                    <span className="mt-0.5 flex min-w-0 items-center gap-2 text-xs text-ink-3">
                      {r.meta && <span className="shrink-0">{r.meta}</span>}
                      {r.meta && <span aria-hidden>·</span>}
                      <span className="truncate font-mono text-[0.72rem]">{r.url}</span>
                    </span>
                  </span>
                  <span
                    className={`inline-flex shrink-0 items-center gap-1 rounded-sm border px-2 py-1 text-[0.72rem] font-medium transition-colors ${
                      isCopied ? "border-accent text-accent" : "border-line text-ink-2 group-hover:border-ink group-hover:text-ink"
                    }`}
                  >
                    <Icon name={isCopied ? "check" : "copy"} size={12} />
                    {isCopied ? "Copied" : "Copy MD"}
                  </span>
                </button>
              </li>
            );
          })}
        </ul>
      )}
    </div>
  );
}
