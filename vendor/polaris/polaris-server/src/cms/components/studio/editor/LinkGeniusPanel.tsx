"use client";

import { useDeferredValue, useMemo } from "react";
import { suggestLinks, type LinkSuggestion, type LinkTarget, type LinkTargetType } from "@cms/journal/internal-links";
import { Icon, type StudioIconName } from "../icons";
import { Tag, buttonCls } from "../ui";

const TYPE_ICON: Record<LinkTargetType, StudioIconName> = { Article: "articles", Hub: "external", Stitch: "star", Tool: "list" };

/** Internal-link suggestions from phrases in the draft (posts, pages, blog listings). Insert links in place. */
export function LinkGeniusPanel({ content, index, host, onInsert }: { content: string; index: LinkTarget[]; host: string; onInsert(s: LinkSuggestion): void }) {
  const deferred = useDeferredValue(content);
  const suggestions = useMemo(() => suggestLinks(deferred, index, { host }), [deferred, index, host]);

  if (!suggestions.length) {
    return <p className="py-3 text-sm text-ink-3">{content.trim() ? "No unlinked mentions found. Name a page or another post and suggestions appear here." : "Start writing; suggestions appear as you mention pages and other posts."}</p>;
  }
  return (
    <ul className="-my-1 divide-y divide-line">
      {suggestions.map((s) => (
        <li key={s.url} className="flex items-center gap-3 py-2.5">
          <Icon name={TYPE_ICON[s.type]} size={15} className="text-ink-3" />
          <div className="min-w-0 flex-1">
            <p className="truncate text-[0.8125rem] text-ink">
              <span className="font-medium">&ldquo;{s.phrase}&rdquo;</span>
            </p>
            <p className="flex items-center gap-1.5 truncate text-xs text-ink-3">
              {s.isPillar && <Tag icon="star">Pillar</Tag>}
              <span className="truncate">{s.url}</span>
            </p>
          </div>
          <button type="button" onClick={() => onInsert(s)} className={buttonCls("outline", "sm")}>
            Link
          </button>
        </li>
      ))}
    </ul>
  );
}
