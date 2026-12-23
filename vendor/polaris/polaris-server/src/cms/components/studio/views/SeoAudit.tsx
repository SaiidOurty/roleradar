"use client";

import { useState } from "react";
import { STUDIO_PATH } from "@cms/journal/config";
import type { SiteAudit, SiteIssue } from "@cms/journal/seo-advice";
import { Icon } from "../icons";
import { Empty, PageHeader, Panel, Stat, Tag, buttonCls } from "../ui";

const LABEL = { high: "Fix first", medium: "Worth doing", low: "Nice to have" } as const;
const SHOWN = 8;

/** Everything that holds the blog back in search, worst first, with the fix and the articles it concerns. */
export function SeoAudit({ audit }: { audit: SiteAudit }) {
  const n = (s: SiteIssue["severity"]) => audit.issues.filter((i) => i.severity === s).length;
  return (
    <div className="space-y-6">
      <PageHeader title="SEO audit" description="Problems across the whole blog, the most important first. Checked fresh each time you open this page." />
      {!audit.live ? (
        <Empty title="Nothing to check yet">The audit starts with your first published article.</Empty>
      ) : (
        <>
          <div className="st-nums">
            <Stat label="Healthy articles" value={`${audit.health}%`} tone={audit.health >= 80 ? "good" : audit.health >= 50 ? "neutral" : "bad"} hint={`of ${audit.live} live`} />
            <Stat label="Fix first" value={n("high")} tone={n("high") ? "bad" : "good"} />
            <Stat label="Worth doing" value={n("medium")} />
            <Stat label="Nice to have" value={n("low")} />
          </div>
          {!audit.issues.length && <Empty title="All clear">No problems found on your live articles.</Empty>}
          {audit.issues.map((i) => (
            <Issue key={i.id} issue={i} />
          ))}
        </>
      )}
    </div>
  );
}

function Issue({ issue }: { issue: SiteIssue }) {
  const [all, setAll] = useState(false);
  const rows = all ? issue.articles : issue.articles.slice(0, SHOWN);
  return (
    <Panel title={`${issue.title} (${issue.articles.length})`} description={issue.fix} actions={<Tag tone={issue.severity === "high" ? "danger" : undefined} solid={issue.severity === "medium"}>{LABEL[issue.severity]}</Tag>}>
      <ul className="-mx-2">
        {rows.map((a, k) => (
          <li key={`${a.id}-${k}`}>
            <a href={`${STUDIO_PATH}/articles/${a.id}`} className="st-row flex items-center gap-3 px-2 py-2.5">
              <span className="min-w-0 flex-1">
                <span className="block truncate text-sm font-semibold">{a.title}</span>
                <span className="block text-xs text-ink-3 [overflow-wrap:anywhere]">{a.detail}</span>
              </span>
              <Icon name="chevronRight" className="text-ink-3" />
            </a>
          </li>
        ))}
      </ul>
      {issue.articles.length > SHOWN && (
        <button type="button" onClick={() => setAll((v) => !v)} className={`${buttonCls("ghost", "sm")} mt-2`}>
          {all ? "Show fewer" : `Show all ${issue.articles.length}`}
        </button>
      )}
    </Panel>
  );
}
