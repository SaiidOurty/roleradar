"use client";

import { useMemo, useState } from "react";
import { cms } from "@cms/studio/client";
import { Icon } from "../icons";
import { Empty, Notice, Panel, buttonCls, checkboxCls } from "../ui";
import { Chip, SearchField, useCopy } from "./shared";
import { TypeIcon } from "./LinkGenius";
import type { SiteUrl, SiteUrlType } from "./site-urls.server";

const TYPES: SiteUrlType[] = ["Page", "Category", "Article", "Hub", "Stitch", "Tool"];
const PLURAL: Record<SiteUrlType, string> = { Page: "Pages", Category: "Blog listings", Article: "Posts", Hub: "Hubs", Stitch: "Case studies", Tool: "Tools" };

type Result = { ok: true; submitted: number; status: number } | { ok: false; error: string };

export function IndexNowManager({ urls, indexNowKey, siteUrl }: { urls: SiteUrl[]; indexNowKey: string; siteUrl: string }) {
  const [selected, setSelected] = useState<Set<string>>(() => new Set(urls.map((u) => u.url)));
  const [type, setType] = useState<SiteUrlType | "all">("all");
  const [q, setQ] = useState("");
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<Result | null>(null);
  const { copied, copy } = useCopy();

  const counts = useMemo(() => Object.fromEntries(TYPES.map((t) => [t, urls.filter((u) => u.type === t).length])) as Record<SiteUrlType, number>, [urls]);
  const needle = q.trim().toLowerCase();
  const visible = urls.filter((u) => (type === "all" || u.type === type) && (!needle || u.path.toLowerCase().includes(needle) || u.label.toLowerCase().includes(needle)));
  const visibleSelected = visible.filter((u) => selected.has(u.url)).length;

  const setMany = (list: SiteUrl[], on: boolean) =>
    setSelected((s) => {
      const next = new Set(s);
      for (const u of list) {
        if (on) next.add(u.url);
        else next.delete(u.url);
      }
      return next;
    });

  async function submit() {
    const list = urls.filter((u) => selected.has(u.url)).map((u) => u.url);
    if (!list.length) return;
    setBusy(true);
    setResult(null);
    try {
      const r = await cms<{ ok: boolean; status: number; submitted: number; response?: string | null; error?: string }>("/api/cms/indexnow", { urls: list });
      setResult(r.ok ? { ok: true, submitted: r.submitted, status: r.status } : { ok: false, error: `IndexNow answered HTTP ${r.status}${r.response ? `: ${r.response.slice(0, 200)}` : ""}` });
    } catch (e) {
      setResult({ ok: false, error: e instanceof Error ? e.message : "Submit failed" });
    } finally {
      setBusy(false);
    }
  }

  const keyUrl = indexNowKey ? `${siteUrl}/${indexNowKey}.txt` : "";

  return (
    <div className="space-y-6">
      {indexNowKey ? (
        <Panel title="Setup" description="IndexNow tells Bing, Yandex, Seznam, Naver and Yep about new or changed pages in one request. Search engines verify ownership by fetching the key file.">
          <dl className="grid gap-x-4 gap-y-3 text-sm sm:grid-cols-[7rem_1fr]">
            <dt className="label pt-1">API key</dt>
            <dd className="flex min-w-0 items-center gap-2">
              <code className="min-w-0 truncate rounded-sm bg-sunken px-2 py-1 font-mono text-[0.78rem] text-ink">{indexNowKey}</code>
              <button type="button" className={buttonCls("ghost", "sm")} onClick={() => void copy(indexNowKey, "key")}>
                <Icon name={copied === "key" ? "check" : "copy"} size={13} className={copied === "key" ? "text-positive" : ""} />
                {copied === "key" ? "Copied" : "Copy"}
              </button>
            </dd>
            <dt className="label pt-1">Key file</dt>
            <dd className="min-w-0">
              <a href={keyUrl} target="_blank" rel="noopener" className="inline-flex max-w-full items-center gap-1 break-all font-mono text-[0.78rem] text-ink underline-offset-4 hover:underline">
                {keyUrl}
                <Icon name="external" size={12} className="text-ink-3" />
              </a>
              <p className="mt-1 text-xs text-ink-3">Served by the site from the INDEXNOW_KEY environment variable; it should return the key as plain text.</p>
            </dd>
          </dl>
        </Panel>
      ) : (
        <Notice tone="warn" title="IndexNow is not set up">
          <ol className="mt-1 list-decimal space-y-1 pl-5">
            <li>Generate a key: any 8–128 letters, digits or dashes (for example a UUID without braces).</li>
            <li>
              Set it as the environment variable <code className="rounded-sm bg-sunken px-1 font-mono text-[0.78rem] text-ink">INDEXNOW_KEY</code> and redeploy.
            </li>
            <li>
              The site then serves <code className="rounded-sm bg-sunken px-1 font-mono text-[0.78rem] text-ink">{siteUrl}/&lt;key&gt;.txt</code> automatically; no file to upload.
            </li>
          </ol>
        </Notice>
      )}

      {result &&
        (result.ok ? (
          <Notice tone="success">
            <span className="tnum">{result.submitted}</span> URL{result.submitted === 1 ? "" : "s"} submitted successfully (HTTP {result.status}).
          </Notice>
        ) : (
          <Notice tone="error">{result.error}</Notice>
        ))}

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
        <SearchField value={q} onChange={setQ} placeholder="Filter paths…" className="w-full lg:w-64" />
      </div>

      <div className="flex flex-wrap items-center justify-between gap-3 st-card px-4 py-2.5">
        <div className="flex flex-wrap items-center gap-2">
          <button type="button" className={buttonCls("ghost", "sm")} onClick={() => setMany(visible, true)} disabled={visibleSelected === visible.length}>
            Select all{type !== "all" || needle ? " shown" : ""}
          </button>
          <button type="button" className={buttonCls("ghost", "sm")} onClick={() => setMany(visible, false)} disabled={!visibleSelected}>
            Deselect all{type !== "all" || needle ? " shown" : ""}
          </button>
          <span className="tnum text-xs text-ink-3">
            {selected.size} of {urls.length} selected
          </span>
        </div>
        <button type="button" className={buttonCls("primary")} disabled={!indexNowKey || !selected.size || busy} onClick={() => void submit()}>
          <Icon name="indexnow" size={14} />
          {busy ? "Submitting…" : (
            <>
              Submit <span className="tnum">{selected.size}</span> URL{selected.size === 1 ? "" : "s"}
            </>
          )}
        </button>
      </div>

      {!visible.length ? (
        <Empty title="Nothing matches">Try another type or search.</Empty>
      ) : (
        <ul className="divide-y divide-line overflow-hidden st-card">
          {visible.map((u) => (
            <li key={u.url}>
              <label className="flex cursor-pointer items-center gap-3 px-4 py-2 hover:bg-sunken">
                <input
                  type="checkbox"
                  className={checkboxCls}
                  checked={selected.has(u.url)}
                  onChange={(e) => setMany([u], e.target.checked)}
                />
                <span className="hidden w-24 shrink-0 items-center gap-1.5 text-xs text-ink-3 sm:flex">
                  <TypeIcon type={u.type} size={13} />
                  {u.type}
                </span>
                <span className="min-w-0 flex-1">
                  <span className="block truncate font-mono text-[0.78rem] text-ink">{u.url}</span>
                  <span className="block truncate text-xs text-ink-3">{u.label}</span>
                </span>
                <a href={u.url} target="_blank" rel="noopener" aria-label={`Open ${u.path}`} onClick={(e) => e.stopPropagation()} className="grid size-8 shrink-0 place-items-center rounded-sm text-ink-3 hover:bg-raised hover:text-ink">
                  <Icon name="external" size={14} />
                </a>
              </label>
            </li>
          ))}
        </ul>
      )}

      <p className="text-xs text-ink-3">
        Submit only pages that are new or changed; resubmitting unchanged URLs can get the key ignored. Articles are submitted automatically when they are published.
      </p>
    </div>
  );
}
