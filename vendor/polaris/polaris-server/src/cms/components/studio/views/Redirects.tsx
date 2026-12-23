"use client";

import { useRef, useState } from "react";
import { cms } from "@cms/studio/client";
import type { MissingRow, RedirectRow } from "@cms/studio/redirects.server";
import { Icon } from "../icons";
import { Notice, PageHeader, Panel, Tag, buttonCls, inputCls, selectCls, timeAgo } from "../ui";
import { REDIRECT_FOLDERS } from "@cms/studio/site-adapter";
import { ConfirmButton, IconButton } from "../tools/shared";

type Lists = { redirects: RedirectRow[]; missing: MissingRow[] };

export function Redirects(props: Lists & { loadError?: string | undefined }) {
  const [lists, setLists] = useState<Lists>(props);
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [code, setCode] = useState("301");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState(props.loadError ?? "");
  const toRef = useRef<HTMLInputElement>(null);

  async function run(body: Record<string, unknown>) {
    setBusy(true);
    setError("");
    try {
      setLists(await cms<Lists>("/api/cms/seo", body));
      return true;
    } catch (e) {
      setError(e instanceof Error ? e.message : "That did not work. Try again.");
      return false;
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="space-y-6">
      <PageHeader title="Redirects" description="Send old addresses to the right page, so links and rankings are not lost. Changing the slug of a live article adds one for you." />
      {error && <Notice tone="error">{error}</Notice>}
      <Panel title="Add a redirect" description={REDIRECT_FOLDERS ? `Works for addresses under ${REDIRECT_FOLDERS.join(" or ")}.` : undefined}>
        <form
          className="grid gap-3 md:grid-cols-[1fr_1fr_auto_auto] md:items-end"
          onSubmit={async (e) => {
            e.preventDefault();
            if (await run({ action: "add-redirect", from, to, code: Number(code) })) {
              setFrom("");
              setTo("");
            }
          }}
        >
          <label className="block">
            <span className="label">Old address</span>
            <input required value={from} onChange={(e) => setFrom(e.target.value)} placeholder="/blog/old-post" className={`${inputCls} mt-1.5`} />
          </label>
          <label className="block">
            <span className="label">New address</span>
            <input ref={toRef} required={code !== "410"} disabled={code === "410"} value={to} onChange={(e) => setTo(e.target.value)} placeholder="/blog/new-post/" className={`${inputCls} mt-1.5`} />
          </label>
          <label className="block">
            <span className="label">Type</span>
            <select value={code} onChange={(e) => setCode(e.target.value)} className={`${selectCls} mt-1.5`}>
              <option value="301">Moved for good (301)</option>
              <option value="302">Moved for now (302)</option>
              <option value="410">Removed (410)</option>
            </select>
          </label>
          <button type="submit" disabled={busy} className={buttonCls("primary")}>
            Add
          </button>
        </form>
      </Panel>

      <div className="grid items-start gap-6 xl:grid-cols-2">
        <Panel title="Missing pages" description="Addresses people asked for that do not exist. The most visited come first.">
          {!lists.missing.length ? (
            <p className="py-2 text-sm text-ink-3">None so far.</p>
          ) : (
            <ul className="divide-y divide-line">
              {lists.missing.map((m) => (
                <li key={m.path} className="flex items-center gap-2 py-2.5">
                  <div className="min-w-0 flex-1">
                    <p className="text-sm font-semibold [overflow-wrap:anywhere]">{m.path}</p>
                    <p className="tnum text-xs text-ink-3 [overflow-wrap:anywhere]">
                      {m.hits} {m.hits === 1 ? "visit" : "visits"} · {timeAgo(m.lastAt)}
                      {m.referrer && ` · from ${m.referrer.replace(/^https?:\/\//, "")}`}
                    </p>
                  </div>
                  <button
                    type="button"
                    className={buttonCls("outline", "sm")}
                    onClick={() => {
                      setFrom(m.path);
                      setCode("301");
                      setTimeout(() => toRef.current?.focus());
                    }}
                  >
                    Redirect
                  </button>
                  <IconButton icon="close" label={`Dismiss ${m.path}`} disabled={busy} onClick={() => void run({ action: "dismiss-missing", path: m.path })} />
                </li>
              ))}
            </ul>
          )}
        </Panel>

        <Panel title={`Active redirects (${lists.redirects.length})`}>
          {!lists.redirects.length ? (
            <p className="py-2 text-sm text-ink-3">No redirects yet.</p>
          ) : (
            <ul className="divide-y divide-line">
              {lists.redirects.map((r) => (
                <li key={r.id} className="flex items-center gap-3 py-2.5">
                  <div className="min-w-0 flex-1 text-sm [overflow-wrap:anywhere]">
                    <p className="font-semibold">{r.fromPath}</p>
                    <p className="flex items-start gap-1 text-ink-2">
                      {r.code === 410 ? "Removed" : <><Icon name="chevronRight" size={14} className="mt-1 text-ink-3" /> {r.toUrl}</>}
                    </p>
                    <p className="tnum mt-1 flex items-center gap-2 text-xs text-ink-3">
                      <Tag>{r.code}</Tag> {r.auto && <Tag>Automatic</Tag>} {r.hits} {r.hits === 1 ? "visit" : "visits"}
                    </p>
                  </div>
                  <ConfirmButton label={`Delete redirect from ${r.fromPath}`} busy={busy} onConfirm={async () => void (await run({ action: "delete-redirect", id: r.id }))} />
                </li>
              ))}
            </ul>
          )}
        </Panel>
      </div>
    </div>
  );
}
