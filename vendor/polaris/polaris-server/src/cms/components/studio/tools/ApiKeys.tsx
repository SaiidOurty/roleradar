"use client";

import { useState } from "react";
import { cms } from "@cms/studio/client";
import { Icon } from "../icons";
import { Empty, Notice, Panel, Tag, buttonCls, fmtDate, inputCls, selectCls } from "../ui";
import { ConfirmButton, useCopy } from "./shared";

export interface ApiKeyRow {
  id: number;
  name: string;
  keyPrefix: string;
  scope: "read" | "write";
  expiresAt: string | null;
  revoked: boolean;
  createdAt: string;
  lastUsedAt: string | null;
}

const expired = (k: ApiKeyRow) => k.expiresAt !== null && Date.parse(k.expiresAt) <= Date.now();

export function ApiKeys({ initial, loadError }: { initial: ApiKeyRow[]; loadError?: string | undefined }) {
  const [keys, setKeys] = useState(initial);
  const [name, setName] = useState("");
  const [scope, setScope] = useState<"read" | "write">("write");
  const [days, setDays] = useState("0");
  const [creating, setCreating] = useState(false);
  const [fresh, setFresh] = useState<{ key: string; name: string } | null>(null);
  const [error, setError] = useState<string | null>(loadError ?? null);
  const [busy, setBusy] = useState<number | null>(null);
  const { copied, copy } = useCopy(2000);

  async function refresh() {
    const r = await cms<{ keys: ApiKeyRow[] }>("/api/cms/keys", { action: "list" });
    setKeys(r.keys);
  }

  async function create() {
    if (!name.trim()) return;
    setCreating(true);
    setError(null);
    try {
      const r = await cms<{ key: string; record: ApiKeyRow }>("/api/cms/keys", { action: "create", name: name.trim(), scope, days: Number(days) });
      setFresh({ key: r.key, name: r.record.name });
      setName("");
      await refresh();
    } catch (e) {
      setError(e instanceof Error ? `Could not create the key: ${e.message}` : "Could not create the key. Is the cms_api_keys table migrated?");
    } finally {
      setCreating(false);
    }
  }

  async function revoke(id: number) {
    setBusy(id);
    setError(null);
    try {
      await cms("/api/cms/keys", { action: "revoke", id });
      await refresh();
    } catch (e) {
      setError(e instanceof Error ? e.message : "Revoke failed");
    } finally {
      setBusy(null);
    }
  }

  const active = keys.filter((k) => !k.revoked && !expired(k)).length;

  return (
    <Panel title="Keys" description={`${active} active · no key can change other keys, or delete a backup.`}>
      <div className="space-y-4">
        <form
          className="flex flex-col gap-2 sm:flex-row"
          onSubmit={(e) => {
            e.preventDefault();
            void create();
          }}
        >
          <label className="min-w-0 flex-1">
            <span className="sr-only">Key name</span>
            <input value={name} onChange={(e) => setName(e.target.value)} maxLength={60} placeholder="Name (e.g. Content agent, n8n, Zapier)" className={inputCls} />
          </label>
          <select aria-label="What the key can do" value={scope} onChange={(e) => setScope(e.target.value as "read" | "write")} className={`${selectCls} sm:w-auto`}>
            <option value="write">Read and write</option>
            <option value="read">Read only</option>
          </select>
          <select aria-label="Expires" value={days} onChange={(e) => setDays(e.target.value)} className={`${selectCls} sm:w-auto`}>
            <option value="0">Never expires</option>
            <option value="30">30 days</option>
            <option value="90">90 days</option>
            <option value="365">1 year</option>
          </select>
          <button type="submit" className={buttonCls("primary")} disabled={!name.trim() || creating}>
            <Icon name="plus" size={14} />
            {creating ? "Creating…" : "Create key"}
          </button>
        </form>

        {error && <Notice tone="error">{error}</Notice>}

        {fresh && (
          <div className="rounded-md bg-accent-wash p-4" role="status">
            <p className="flex items-center gap-1.5 text-sm font-medium text-ink">
              <Icon name="warning" size={14} /> Copy the key for &ldquo;{fresh.name}&rdquo; now. It won&rsquo;t be shown again.
            </p>
            <div className="mt-2.5 flex flex-col gap-2 sm:flex-row sm:items-center">
              <code className="min-w-0 flex-1 break-all rounded-sm bg-sunken px-2.5 py-2 font-mono text-[0.8rem] text-ink">{fresh.key}</code>
              <div className="flex gap-2">
                <button type="button" className={buttonCls("outline", "sm")} onClick={() => void copy(fresh.key, "fresh")}>
                  <Icon name={copied === "fresh" ? "check" : "copy"} size={13} className={copied === "fresh" ? "text-positive" : ""} />
                  {copied === "fresh" ? "Copied" : "Copy"}
                </button>
                <button type="button" className={buttonCls("ghost", "sm")} onClick={() => setFresh(null)}>
                  Done
                </button>
              </div>
            </div>
          </div>
        )}

        {!keys.length ? (
          <Empty title="No keys yet">Create one for each agent or automation, so you can revoke them one at a time.</Empty>
        ) : (
          <ul className="divide-y divide-line rounded-md border border-line">
            {keys.map((k) => (
              <li key={k.id} className={`flex items-center gap-3 px-4 py-3 ${k.revoked ? "opacity-55" : ""}`}>
                <Icon name="keys" size={16} className="shrink-0 text-ink-3" />
                <div className="min-w-0 flex-1">
                  <p className="flex flex-wrap items-center gap-2 text-sm font-medium text-ink">
                    <span className="truncate">{k.name}</span>
                    {k.scope === "read" && <Tag>Read only</Tag>}
                    {k.revoked ? <Tag tone="danger">Revoked</Tag> : expired(k) && <Tag tone="danger">Expired</Tag>}
                  </p>
                  <p className="mt-0.5 font-mono text-[0.72rem] text-ink-2">
                    {k.keyPrefix}
                    <span className="tracking-widest text-ink-3">••••••••</span>
                  </p>
                  <p className="tnum mt-0.5 text-xs text-ink-3">
                    Created {fmtDate(k.createdAt)} · {k.lastUsedAt ? `last used ${fmtDate(k.lastUsedAt, true)}` : "never used"}
                    {k.expiresAt && ` · ${expired(k) ? "expired" : "expires"} ${fmtDate(k.expiresAt)}`}
                  </p>
                </div>
                {!k.revoked && <ConfirmButton label="Revoke key" confirmLabel="Revoke" onConfirm={() => revoke(k.id)} busy={busy === k.id} />}
              </li>
            ))}
          </ul>
        )}
      </div>
    </Panel>
  );
}

/** Code block with a copy button (used by the docs on the API page). */
export function CodeBlock({ code, label }: { code: string; label: string }) {
  const { copied, copy } = useCopy();
  return (
    <div className="overflow-hidden rounded-sm border border-line">
      <div className="flex items-center justify-between border-b border-line bg-sunken px-3 py-1.5">
        <span className="label">{label}</span>
        <button type="button" onClick={() => void copy(code)} className={`inline-flex items-center gap-1 text-[0.72rem] font-medium ${copied ? "text-positive" : "text-ink-2 hover:text-ink"}`}>
          <Icon name={copied ? "check" : "copy"} size={12} />
          {copied ? "Copied" : "Copy"}
        </button>
      </div>
      <pre className="overflow-x-auto bg-raised p-3 font-mono text-[0.75rem] leading-relaxed text-ink-2">{code}</pre>
    </div>
  );
}
