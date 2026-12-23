"use client";

import { useState } from "react";
import { cms } from "@cms/studio/client";
import { Icon } from "../icons";
import { Notice, PageHeader, Panel, Tag, buttonCls, fmtDate, timeAgo } from "../ui";
import { ConfirmButton } from "../tools/shared";

export interface SessionRow {
  id: number;
  ip: string;
  userAgent: string;
  createdAt: string;
  lastSeenAt: string;
  current: boolean;
}
export interface LoginRow {
  id: number;
  ip: string;
  userAgent: string;
  ok: boolean;
  createdAt: string;
}
export interface SetupCheck {
  label: string;
  ok: boolean;
  fix: string;
}

/** "Chrome on macOS" from a user agent string; good enough to recognise your own devices. */
function device(ua: string) {
  const browser = /Edg\//.test(ua) ? "Edge" : /OPR\//.test(ua) ? "Opera" : /Firefox\//.test(ua) ? "Firefox" : /Chrome\//.test(ua) ? "Chrome" : /Safari\//.test(ua) ? "Safari" : "";
  const os = /iPhone|iPad/.test(ua) ? "iOS" : /Android/.test(ua) ? "Android" : /Mac OS X/.test(ua) ? "macOS" : /Windows/.test(ua) ? "Windows" : /Linux/.test(ua) ? "Linux" : "";
  return browser ? `${browser}${os ? ` on ${os}` : ""}` : ua.split(/[ /]/)[0] || "Unknown device";
}

/** Who is signed in, who tried to, and whether the server is set up safely. */
export function Security(props: { sessions: SessionRow[]; logins: LoginRow[]; checks: SetupCheck[]; loadError?: string | undefined }) {
  const [sessions, setSessions] = useState(props.sessions);
  const [logins, setLogins] = useState(props.logins);
  const [error, setError] = useState(props.loadError ?? "");
  const [busy, setBusy] = useState(false);
  const others = sessions.filter((s) => !s.current).length;

  async function run(body: Record<string, unknown>) {
    setBusy(true);
    setError("");
    try {
      const r = await cms<{ sessions: SessionRow[]; logins: LoginRow[] }>("/api/cms/security", body);
      setSessions(r.sessions);
      setLogins(r.logins);
    } catch (e) {
      setError(e instanceof Error ? e.message : "That did not work. Try again.");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="space-y-6">
      <PageHeader title="Security" description="See where you are signed in, check recent sign-ins and sign out devices you do not use." />
      {error && <Notice tone="error">{error}</Notice>}
      <div className="grid items-start gap-6 lg:grid-cols-2">
        <Panel
          title="Signed-in devices"
          description="A device is signed out after 7 days without use, or 30 days in total."
          actions={
            others > 0 && (
              <button type="button" disabled={busy} onClick={() => void run({ action: "revoke-others" })} className={buttonCls("outline", "sm")}>
                Sign out others
              </button>
            )
          }
        >
          <ul className="divide-y divide-line">
            {sessions.map((s) => (
              <li key={s.id} className="flex items-center gap-3 py-3 first:pt-0 last:pb-0">
                <div className="min-w-0 flex-1">
                  <p className="flex flex-wrap items-center gap-2 text-sm font-semibold">
                    {device(s.userAgent)} {s.current && <Tag tone="good">This device</Tag>}
                  </p>
                  <p className="tnum mt-1 break-words text-xs text-ink-3">
                    {s.ip} · signed in {fmtDate(s.createdAt, true)} · active {timeAgo(s.lastSeenAt)}
                  </p>
                </div>
                {!s.current && <ConfirmButton icon="logout" label="Sign out this device" confirmLabel="Sign out" busy={busy} onConfirm={() => run({ action: "revoke", id: s.id })} />}
              </li>
            ))}
          </ul>
        </Panel>

        <Panel title="Server setup" description="These are set in the site's environment.">
          <ul className="space-y-3">
            {props.checks.map((c) => (
              <li key={c.label} className="flex items-start gap-3 text-sm">
                <Icon name={c.ok ? "check" : "warning"} size={18} className={`mt-0.5 ${c.ok ? "text-positive" : "text-danger"}`} />
                <span>
                  <span className="font-semibold">{c.label}</span>
                  {!c.ok && <span className="mt-0.5 block text-ink-2">{c.fix}</span>}
                </span>
              </li>
            ))}
          </ul>
        </Panel>
      </div>

      <Panel title="Recent sign-ins" description="After 8 failed tries in 15 minutes, an address has to wait.">
        {!logins.length ? (
          <p className="py-4 text-sm text-ink-3">No sign-ins recorded yet.</p>
        ) : (
          <ul className="divide-y divide-line">
            {logins.map((l) => (
              <li key={l.id} className="flex flex-wrap items-center gap-x-3 gap-y-1 py-2.5 text-sm">
                <span className="w-20">
                  <Tag tone={l.ok ? "good" : "danger"}>{l.ok ? "Signed in" : "Failed"}</Tag>
                </span>
                <span className="min-w-0 flex-1 truncate font-medium">{device(l.userAgent)}</span>
                <span className="tnum text-xs text-ink-3">
                  {l.ip} · {fmtDate(l.createdAt, true)}
                </span>
              </li>
            ))}
          </ul>
        )}
      </Panel>
    </div>
  );
}
