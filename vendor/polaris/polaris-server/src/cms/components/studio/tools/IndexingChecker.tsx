"use client";

import { Fragment, useMemo, useRef, useState } from "react";
import { cms } from "@cms/studio/client";
import { Icon } from "../icons";
import { Empty, Notice, Panel, Stat, Tag, buttonCls, fmtDate } from "../ui";
import { Chip, IconButton, SearchField, Spinner } from "./shared";
import { TypeIcon } from "./LinkGenius";
import type { SiteUrl, SiteUrlType } from "./site-urls.server";

interface Inspection {
  url: string;
  verdict: "PASS" | "FAIL" | "NEUTRAL" | "PARTIAL" | "VERDICT_UNSPECIFIED" | "error";
  coverageState?: string | null;
  lastCrawlTime?: string | null;
  robotsTxtState?: string | null;
  indexingState?: string | null;
  googleCanonical?: string | null;
  error?: string;
}
type Bucket = "indexed" | "not" | "unknown" | "error";
type RowState = { status: "pending" } | { status: "done"; result: Inspection; bucket: Bucket };

const bucketOf = (v: Inspection["verdict"]): Bucket => (v === "PASS" ? "indexed" : v === "FAIL" ? "not" : v === "error" ? "error" : "unknown");
const TYPES: SiteUrlType[] = ["Page", "Category", "Article", "Hub", "Stitch", "Tool"];
const PLURAL: Record<SiteUrlType, string> = { Page: "Pages", Category: "Blog listings", Article: "Posts", Hub: "Hubs", Stitch: "Case studies", Tool: "Tools" };
const DELAY_MS = 350;

export function IndexingChecker({ urls, configured, siteUrl, host }: { urls: SiteUrl[]; configured: boolean; siteUrl: string; host: string }) {
  const [state, setState] = useState<Record<string, RowState>>({});
  const [type, setType] = useState<SiteUrlType | "all">("all");
  const [bucket, setBucket] = useState<Bucket | null>(null);
  const [q, setQ] = useState("");
  const [open, setOpen] = useState<string | null>(null);
  const [scan, setScan] = useState<{ done: number; total: number } | null>(null);
  const [ping, setPing] = useState<Record<string, "sending" | "sent" | "failed">>({});
  const stopRef = useRef(false);

  async function check(url: string) {
    setState((s) => ({ ...s, [url]: { status: "pending" } }));
    let result: Inspection;
    try {
      result = await cms<Inspection>("/api/cms/indexing", { url });
    } catch (e) {
      result = { url, verdict: "error", error: e instanceof Error ? e.message : "Request failed" };
    }
    setState((s) => ({ ...s, [url]: { status: "done", result, bucket: bucketOf(result.verdict) } }));
  }

  async function scanAll(list: SiteUrl[]) {
    stopRef.current = false;
    setScan({ done: 0, total: list.length });
    for (let i = 0; i < list.length; i++) {
      if (stopRef.current) break;
      await check(list[i]!.url);
      setScan({ done: i + 1, total: list.length });
      if (i < list.length - 1) await new Promise((r) => setTimeout(r, DELAY_MS));
    }
    setScan(null);
  }

  async function submitIndexNow(url: string) {
    setPing((p) => ({ ...p, [url]: "sending" }));
    try {
      const r = await cms<{ ok: boolean }>("/api/cms/indexnow", { urls: [url] });
      setPing((p) => ({ ...p, [url]: r.ok ? "sent" : "failed" }));
    } catch {
      setPing((p) => ({ ...p, [url]: "failed" }));
    }
  }

  const counts = useMemo(() => Object.fromEntries(TYPES.map((t) => [t, urls.filter((u) => u.type === t).length])) as Record<SiteUrlType, number>, [urls]);
  const summary = useMemo(() => {
    const out: Record<Bucket, number> = { indexed: 0, not: 0, unknown: 0, error: 0 };
    for (const s of Object.values(state)) if (s.status === "done") out[s.bucket]++;
    return out;
  }, [state]);
  const anyResult = Object.values(summary).some(Boolean);

  const byType = urls.filter((u) => type === "all" || u.type === type);
  const needle = q.trim().toLowerCase();
  const visible = byType.filter((u) => {
    if (needle && !u.path.toLowerCase().includes(needle) && !u.label.toLowerCase().includes(needle)) return false;
    if (!bucket) return true;
    const s = state[u.url];
    return s?.status === "done" && s.bucket === bucket;
  });

  return (
    <div className="space-y-6">
      {!configured && <SetupCard siteUrl={siteUrl} host={host} />}

      {anyResult && (
        <div className="space-y-2">
          <div className="st-nums">
            <Stat label="Indexed" value={summary.indexed} tone="good" active={bucket === "indexed"} onClickProps={{ onClick: () => setBucket(bucket === "indexed" ? null : "indexed"), "aria-pressed": bucket === "indexed" }} />
            <Stat label="Not indexed" value={summary.not} tone={summary.not ? "bad" : "neutral"} active={bucket === "not"} onClickProps={{ onClick: () => setBucket(bucket === "not" ? null : "not"), "aria-pressed": bucket === "not" }} />
            <Stat label="Unknown" value={summary.unknown} tone={summary.unknown ? "warn" : "neutral"} active={bucket === "unknown"} onClickProps={{ onClick: () => setBucket(bucket === "unknown" ? null : "unknown"), "aria-pressed": bucket === "unknown" }} />
            <Stat label="Error" value={summary.error} tone={summary.error ? "bad" : "neutral"} active={bucket === "error"} onClickProps={{ onClick: () => setBucket(bucket === "error" ? null : "error"), "aria-pressed": bucket === "error" }} />
          </div>
          {bucket && (
            <button type="button" onClick={() => setBucket(null)} className="text-xs text-accent underline-offset-4 hover:underline">
              Show all
            </button>
          )}
        </div>
      )}

      <div className="flex flex-col gap-3 lg:flex-row lg:items-center lg:justify-between">
        <div className="flex flex-wrap gap-1.5" role="group" aria-label="Filter by type">
          <Chip active={type === "all"} onClick={() => setType("all")} count={urls.length}>
            All
          </Chip>
          {TYPES.filter((t) => counts[t]).map((t) => (
            <Chip key={t} active={type === t} onClick={() => setType(type === t ? "all" : t)} count={counts[t]}>
              {PLURAL[t]}
            </Chip>
          ))}
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <SearchField value={q} onChange={setQ} placeholder="Filter paths…" className="w-full sm:w-56" />
          {scan ? (
            <button type="button" className={buttonCls("outline")} onClick={() => (stopRef.current = true)}>
              <Icon name="close" size={14} /> Stop
            </button>
          ) : (
            <button type="button" className={buttonCls("primary")} disabled={!configured || !byType.length} onClick={() => void scanAll(byType)} title={configured ? undefined : "Set up Search Console access first"}>
              <Icon name="indexing" size={14} /> Scan {type === "all" ? "all " : ""}
              <span className="tnum">{byType.length}</span> URL{byType.length === 1 ? "" : "s"}
            </button>
          )}
        </div>
      </div>

      {scan && (
        <div className="space-y-1.5" aria-live="polite">
          <p className="tnum text-xs text-ink-2">
            Scanning… {scan.done}/{scan.total}
          </p>
          <div className="h-0.5 w-full bg-line">
            <div className="h-full bg-ink transition-[width] duration-300" style={{ width: `${(scan.done / Math.max(1, scan.total)) * 100}%` }} />
          </div>
        </div>
      )}

      {!visible.length ? (
        <Empty title="No URLs here">{bucket ? "No results with that verdict yet." : "Try another type or search."}</Empty>
      ) : (
        <ul className="divide-y divide-line overflow-hidden st-card">
          {visible.map((u) => {
            const s = state[u.url];
            const isOpen = open === u.url;
            const p = ping[u.url];
            return (
              <li key={u.url}>
                <div className="flex items-center gap-3 px-4 py-2.5">
                  <span className="hidden w-24 shrink-0 items-center gap-1.5 text-xs text-ink-3 sm:flex">
                    <TypeIcon type={u.type} size={13} />
                    {u.type}
                  </span>
                  <span className="min-w-0 flex-1">
                    <span className="block truncate font-mono text-[0.78rem] text-ink">{u.path}</span>
                    <span className="block truncate text-xs text-ink-3">{u.label}</span>
                  </span>
                  <span className="shrink-0">
                    <Verdict s={s} />
                  </span>
                  <span className="flex shrink-0 items-center">
                    <IconButton icon="refresh" label="Check now" onClick={() => void check(u.url)} disabled={!configured || s?.status === "pending" || !!scan} spin={s?.status === "pending"} />
                    {p === "sent" ? (
                      <span className="grid size-8 place-items-center text-positive" title="Submitted to IndexNow">
                        <Icon name="check" size={15} />
                      </span>
                    ) : p === "failed" ? (
                      <span className="grid size-8 place-items-center text-danger" title="IndexNow submit failed">
                        <Icon name="warning" size={15} />
                      </span>
                    ) : (
                      <IconButton icon="indexnow" label="Submit to IndexNow" onClick={() => void submitIndexNow(u.url)} disabled={p === "sending"} />
                    )}
                    <span className="hidden sm:contents">
                      <IconButton icon="search" label="Search Google for site:" href={`https://www.google.com/search?q=${encodeURIComponent(`site:${u.url}`)}`} />
                    </span>
                    <IconButton icon="chevronDown" label={isOpen ? "Hide details" : "Show details"} onClick={() => setOpen(isOpen ? null : u.url)} />
                  </span>
                </div>
                {isOpen && (
                  <div className="border-t border-line bg-sunken px-4 py-3 text-xs">
                    <Details s={s} url={u.url} />
                  </div>
                )}
              </li>
            );
          })}
        </ul>
      )}
      <p className="text-xs text-ink-3">Results stay in this tab only; nothing is stored. Google allows about 2,000 inspections a day per property.</p>
    </div>
  );
}

function Verdict({ s }: { s?: RowState | undefined }) {
  if (!s) return <span className="text-xs text-ink-3">-</span>;
  if (s.status === "pending") return <Spinner />;
  switch (s.bucket) {
    case "indexed":
      return (
        <Tag tone="good" icon="check">
          Indexed
        </Tag>
      );
    case "not":
      return (
        <Tag tone="danger" icon="close">
          Not indexed
        </Tag>
      );
    case "unknown":
      return <Tag icon="warning">Unknown</Tag>;
    default:
      return (
        <Tag tone="danger" icon="warning">
          Error
        </Tag>
      );
  }
}

function Details({ s, url }: { s?: RowState | undefined; url: string }) {
  if (!s || s.status === "pending") return <p className="text-ink-3">{s ? "Checking…" : "Not checked yet."}</p>;
  const r = s.result;
  if (r.verdict === "error") return <p className="break-words text-danger">{r.error}</p>;
  const rows: [string, string | null | undefined][] = [
    ["Coverage", r.coverageState],
    ["Indexing", r.indexingState],
    ["Last crawled", r.lastCrawlTime ? fmtDate(r.lastCrawlTime, true) : null],
    ["robots.txt", r.robotsTxtState],
    ["Google canonical", r.googleCanonical],
  ];
  return (
    <dl className="grid grid-cols-[8rem_1fr] gap-x-3 gap-y-1">
      {rows.map(([k, v]) => (
        <Fragment key={k}>
          <dt className="label pt-0.5">{k}</dt>
          <dd className={`min-w-0 break-words ${k === "Google canonical" && v && v !== url ? "font-medium text-ink" : "text-ink-2"}`}>{v || "-"}</dd>
        </Fragment>
      ))}
    </dl>
  );
}

function SetupCard({ siteUrl, host }: { siteUrl: string; host: string }) {
  const bare = host.replace(/^www\./, "").replace(/:\d+$/, "");
  const code = "rounded-sm bg-sunken px-1 py-0.5 font-mono text-[0.78rem] text-ink";
  const steps = [
    <>In Google Cloud Console, enable the <strong className="font-medium text-ink">Google Search Console API</strong>, then open <Crumb parts={["IAM & Admin", "Service Accounts"]} />.</>,
    <>Create a service account. It needs no project roles.</>,
    <>On the account, open <Crumb parts={["Keys", "Add key", "Create new key", "JSON"]} /> and download the file.</>,
    <>In Google Search Console, open the property for <span className={code}>{siteUrl}</span>, then <Crumb parts={["Settings", "Users and permissions"]} />.</>,
    <>Add the service account&rsquo;s email (…@…iam.gserviceaccount.com) as a Full user or Owner.</>,
    <>Paste the whole JSON file into the environment variable <span className={code}>GOOGLE_SERVICE_ACCOUNT_JSON</span> (<Crumb parts={["Vercel", "Project", "Settings", "Environment Variables"]} />).</>,
    <>Optional: for a domain property set <span className={code}>GOOGLE_SEARCH_CONSOLE_SITE_URL</span> to <span className={code}>sc-domain:{bare}</span>. Without it the checker uses <span className={code}>{siteUrl}/</span>.</>,
    <>Redeploy, then come back and scan.</>,
  ];
  return (
    <Panel title={<span className="flex items-center gap-1.5"><Icon name="warning" size={14} /> Setup required</span>} description="The checker reads Google Search Console's URL Inspection API with a service account. It is read-only: nothing is submitted to Google." className="border-ink">
      <ol className="space-y-2 text-sm text-ink-2">
        {steps.map((s, i) => (
          <li key={i} className="flex gap-3">
            <span className="tnum w-5 shrink-0 font-display text-ink">{i + 1}</span>
            <span className="min-w-0">{s}</span>
          </li>
        ))}
      </ol>
      <div className="mt-4">
        <Notice tone="info">Until then you can still submit URLs to IndexNow and open a site: search from each row.</Notice>
      </div>
    </Panel>
  );
}

/** "A > B > C" with chevron icons instead of arrow glyphs. */
export function Crumb({ parts }: { parts: string[] }) {
  return (
    <span className="font-medium text-ink">
      {parts.map((p, i) => (
        <Fragment key={p}>
          {i > 0 && <Icon name="chevronRight" size={12} className="mx-0.5 inline-block align-[-1px] text-ink-3" />}
          {p}
        </Fragment>
      ))}
    </span>
  );
}
