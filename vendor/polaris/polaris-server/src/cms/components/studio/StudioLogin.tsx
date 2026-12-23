"use client";

import { useRouter } from "@cms/studio/nav";
import { useState } from "react";
import { site } from "@cms/site";
import { BRAND_ICON } from "@cms/studio/shell-config";
import { Icon } from "./icons";
import { Notice, buttonCls, inputCls } from "./ui";

export function StudioLogin({ configured }: { configured: boolean }) {
  const router = useRouter();
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [shown, setShown] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError("");
    const res = await fetch("/api/cms/login", { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ username, password }) }).catch(() => null);
    if (res?.ok) return router.refresh();
    setBusy(false);
    const data = (await res?.json().catch(() => ({}))) as { error?: string } | undefined;
    setError(!res ? "Could not reach the server. Check your connection." : res.status === 429 ? "Too many attempts. Try again in 15 minutes." : data?.error || "Invalid username or password");
  }

  return (
    <main className="st-login">
      <form onSubmit={submit}>
        <p className="st-login-brand">
          <span className="st-logo">
            <img src={BRAND_ICON} width={22} height={22} alt="" />
          </span>
          {site.name}
        </p>
        <h1 className="font-display text-[2.25rem] leading-tight">Sign in</h1>
        <p className="mt-1 text-ink-2">Write and manage the blog.</p>
        {!configured ? (
          <div className="mt-6">
            <Notice>
              Set <code className="text-ink">ADMIN_USERNAME</code>, <code className="text-ink">ADMIN_PASSWORD</code> and <code className="text-ink">DATABASE_URL</code> in the environment, then redeploy.
            </Notice>
          </div>
        ) : (
          <>
            <label className="mt-6 block">
              <span className="label">Username</span>
              <input value={username} onChange={(e) => setUsername(e.target.value)} autoComplete="username" autoCapitalize="none" spellCheck={false} required className={`${inputCls} mt-1.5`} />
            </label>
            <div className="mt-4">
              <label className="label" htmlFor="st-password">
                Password
              </label>
              <div className="relative mt-1.5">
                <input id="st-password" type={shown ? "text" : "password"} value={password} onChange={(e) => setPassword(e.target.value)} autoComplete="current-password" required className={`${inputCls} pr-12`} />
                <button type="button" onClick={() => setShown((v) => !v)} aria-label={shown ? "Hide password" : "Show password"} aria-pressed={shown} className="st-iconbtn absolute right-px top-1/2 -translate-y-1/2">
                  <Icon name={shown ? "eyeOff" : "eye"} size={17} />
                </button>
              </div>
            </div>
            {error && (
              <div className="mt-4">
                <Notice tone="error">{error}</Notice>
              </div>
            )}
            <button type="submit" disabled={busy} className={`${buttonCls("primary")} mt-6 w-full`}>
              {busy ? "Signing in…" : "Sign in"}
            </button>
          </>
        )}
      </form>
      <div className="st-paint st-login-art" aria-hidden="true" />
    </main>
  );
}
