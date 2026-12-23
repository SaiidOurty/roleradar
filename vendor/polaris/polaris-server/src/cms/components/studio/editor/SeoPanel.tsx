"use client";

import { useMemo } from "react";
import { analyzeSeo, type SeoInput } from "@cms/journal/seo";
import { adviseArticle } from "@cms/journal/seo-advice";
import { Icon } from "../icons";
import { SeoScore } from "../ui";

/** Live RankMath-style checks (same 11 as Polaris) plus a search-result preview. */
export function SeoPanel(props: SeoInput & { siteUrl: string; path: string; summary?: string[]; host?: string }) {
  const { score, checks, wordCount, density } = useMemo(() => analyzeSeo(props), [props]);
  const advice = useMemo(() => adviseArticle(props), [props]);
  const passed = checks.filter((c) => c.passed).length;
  const title = props.title || "Article title";
  const desc = props.metaDescription || "The meta description shows here. Aim for 50 to 160 characters that make someone click.";

  return (
    <div className="space-y-4">
      <div className="flex items-center gap-3">
        <SeoScore score={score} />
        <div className="text-xs leading-relaxed text-ink-3">
          <p className="text-sm font-medium text-ink">
            {passed} of {checks.length} checks pass
          </p>
          <p className="tnum">
            {wordCount} {wordCount === 1 ? "word" : "words"} · {density.toFixed(2)}% keyword density
          </p>
        </div>
      </div>

      <div className="rounded-md bg-sunken p-4" aria-label="Search result preview">
        <p className="truncate text-[0.72rem] text-ink-3">
          {props.siteUrl.replace(/^https?:\/\//, "")}
          {props.path}
        </p>
        <p className={`mt-0.5 line-clamp-1 text-[0.95rem] leading-snug text-ink ${props.title.length > 60 ? "underline decoration-danger decoration-wavy underline-offset-4" : ""}`}>{title}</p>
        <p className="mt-1 line-clamp-2 text-[0.78rem] leading-relaxed text-ink-2">{desc}</p>
      </div>

      <ul className="space-y-2">
        {checks.map((c) => (
          <li key={c.id} className="flex gap-2 text-[0.8125rem] leading-snug">
            <Icon name={c.passed ? "check" : "close"} size={15} className={`mt-px ${c.passed ? "text-positive" : "text-danger"}`} />
            <span>
              <span className={c.passed ? "text-ink-2" : "text-ink"}>{c.label}</span>
              {!c.passed && <span className="block text-xs text-ink-3">{c.hint}</span>}
            </span>
          </li>
        ))}
      </ul>

      {advice.length > 0 && (
        <div className="border-t border-line pt-4">
          <p className="text-sm font-semibold text-ink">To make it stronger</p>
          <ul className="mt-2 space-y-3">
            {advice.map((a) => (
              <li key={a.id} className="flex gap-2 text-[0.8125rem] leading-snug">
                <Icon name={a.severity === "high" ? "warning" : "chevronRight"} size={15} className={`mt-px ${a.severity === "high" ? "text-danger" : "text-ink-3"}`} />
                <span>
                  <span className="text-ink">{a.title}</span>
                  <span className="block text-xs text-ink-3">{a.fix}</span>
                </span>
              </li>
            ))}
          </ul>
        </div>
      )}
    </div>
  );
}
