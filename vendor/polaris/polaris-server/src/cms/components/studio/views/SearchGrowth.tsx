"use client";

import { useState } from "react";
import { cms } from "@cms/studio/client";
import type { Insight, InsightKind } from "@cms/journal/search-insights";
import type { SearchReport } from "@cms/studio/seo.server";
import { Icon } from "../icons";
import { Empty, Notice, PageHeader, Panel, Tag, buttonCls } from "../ui";
import { Chip } from "../tools/shared";

const KINDS: Record<InsightKind, string> = { "near-top": "Close to the top", "not-covered": "Not answered yet", "low-ctr": "Few clicks", falling: "Losing clicks", split: "Pages compete" };

/** Search Console data as a list of jobs, the biggest estimated gain first. `edit` maps a page URL to its article. */
export function SearchGrowth({ report: first, edit }: { report: SearchReport; edit: Record<string, string> }) {
  const [report, setReport] = useState(first);
  const [kind, setKind] = useState<InsightKind | "">("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const rows = report.insights.filter((i) => !kind || i.kind === kind);

  async function refresh() {
    setBusy(true);
    setError("");
    try {
      setReport(await cms<SearchReport & Record<string, unknown>>("/api/cms/seo", { action: "search", fresh: true }));
    } catch (e) {
      setError(e instanceof Error ? e.message : "Could not refresh");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="space-y-6">
      <PageHeader
        title="Search growth"
        description="What Google already shows your site for, and the change most likely to win more visits."
        actions={
          report.configured && (
            <button type="button" className={buttonCls("outline")} disabled={busy} onClick={() => void refresh()}>
              <Icon name="refresh" size={15} className={busy ? "animate-spin" : ""} /> {busy ? "Refreshing…" : "Refresh"}
            </button>
          )
        }
      />
      {(error || report.error) && <Notice tone="error">{error || report.error}. Check that the service account can read this property in Search Console.</Notice>}
      {!report.configured ? (
        <Panel title="Connect Search Console">
          <ol className="list-decimal space-y-2 pl-5 text-sm text-ink-2">
            <li>Create a Google service account and turn on the Search Console API for its project.</li>
            <li>In Search Console, add the service account&rsquo;s email as a user of this property.</li>
            <li>
              Set <code>GOOGLE_SERVICE_ACCOUNT_JSON</code> and, for a domain property, <code>GOOGLE_SEARCH_CONSOLE_SITE_URL</code> (for example sc-domain:example.com), then redeploy.
            </li>
          </ol>
        </Panel>
      ) : (
        <>
          <div className="flex flex-wrap gap-2">
            <Chip active={!kind} onClick={() => setKind("")} count={report.insights.length}>
              All
            </Chip>
            {(Object.keys(KINDS) as InsightKind[]).map((k) => (
              <Chip key={k} active={kind === k} onClick={() => setKind(k)} count={report.insights.filter((i) => i.kind === k).length}>
                {KINDS[k]}
              </Chip>
            ))}
          </div>
          {!rows.length ? (
            <Empty title="Nothing here yet">A search needs at least 50 views in 28 days before it appears.</Empty>
          ) : (
            <Panel title="Jobs, biggest win first" description={`${report.from} to ${report.to}. Gains are estimates to help you choose, not forecasts.`}>
              <ul className="divide-y divide-line">
                {rows.map((i) => (
                  <Job key={`${i.kind}${i.page}${i.query}`} i={i} edit={edit[i.page.replace(/\/$/, "")]} />
                ))}
              </ul>
            </Panel>
          )}
        </>
      )}
    </div>
  );
}

function Job({ i, edit }: { i: Insight; edit: string | undefined }) {
  const path = i.page.replace(/^https?:\/\/[^/]+/, "") || "/";
  return (
    <li className="grid gap-x-6 gap-y-2 py-4 first:pt-0 last:pb-0 sm:grid-cols-[1fr_auto]">
      <div className="min-w-0">
        <p className="flex flex-wrap items-center gap-2 text-sm font-semibold">
          {i.query || path} <Tag tone={i.kind === "falling" ? "danger" : undefined}>{KINDS[i.kind]}</Tag>
        </p>
        <p className="mt-1 max-w-[70ch] text-sm text-ink-2 [overflow-wrap:anywhere]">{i.action}</p>
        <p className="tnum mt-1.5 text-xs text-ink-3 [overflow-wrap:anywhere]">
          {i.query && `${path} · `}position {i.position || "-"} · {i.impressions.toLocaleString("en-GB")} views · {i.clicks} clicks
        </p>
      </div>
      <div className="flex items-center gap-4 sm:flex-col sm:items-end">
        <p className="tnum text-sm font-bold">{i.kind === "falling" ? `${i.gain} clicks lost` : `about +${i.gain} clicks`}</p>
        <a href={edit ?? i.page} className={buttonCls("outline", "sm")} {...(edit ? {} : { target: "_blank", rel: "noopener" })}>
          {edit ? "Edit article" : "Open page"}
        </a>
      </div>
    </li>
  );
}
