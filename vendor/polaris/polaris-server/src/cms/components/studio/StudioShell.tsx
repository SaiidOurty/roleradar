"use client";

import { useRouter } from "@cms/studio/nav";
import { useEffect, useMemo, useRef, useState } from "react";
import { site } from "@cms/site";
import { STUDIO_PATH } from "@cms/journal/config";
import { cms } from "@cms/studio/client";
import { BRAND_ICON, NAV } from "@cms/studio/shell-config";
import { LOOK_COOKIE, type StudioLook, type StudioTheme } from "@cms/studio/theme";
import { Icon, type StudioIconName } from "./icons";

const LINKS = NAV.flatMap((g) => g.items);
const NEW_ARTICLE = `${STUDIO_PATH}/articles/new`;

const LOGO = (
  <span className="st-logo">
    <img src={BRAND_ICON} width={22} height={22} alt="" />
  </span>
);
const THEME_CHOICES: { key: StudioTheme; label: string; icon: StudioIconName }[] = [
  { key: "light", label: "Light", icon: "sun" },
  { key: "dark", label: "Dark", icon: "moon" },
  { key: "system", label: "Device", icon: "system" },
];

/** `pathname` and `look` come from the server, so the first paint already has the right item, theme and sidebar. */
export function StudioShell({ children, pathname, look: saved }: { children?: React.ReactNode; pathname: string; look: StudioLook }) {
  const router = useRouter();
  const [leaving, setLeaving] = useState(false);
  const [finding, setFinding] = useState(false);
  const [menu, setMenu] = useState(false);
  const [look, setLook] = useState(saved);
  const side = useRef<HTMLElement>(null);
  const opener = useRef<HTMLButtonElement>(null);
  const path = pathname.replace(/\/+$/, "");
  const isActive = (href: string) => (href === "" ? path === STUDIO_PATH : path === STUDIO_PATH + href || path.startsWith(`${STUDIO_PATH}${href}/`));
  const current = (href: string) => (isActive(href) ? ("page" as const) : undefined);
  const mini = look.side === "mini";

  function change(next: Partial<StudioLook>) {
    const l = { ...look, ...next };
    setLook(l);
    document.documentElement.dataset["theme"] = l.theme;
    document.documentElement.dataset["side"] = l.side;
    document.cookie = `${LOOK_COOKIE}=${l.theme}.${l.side}; path=${STUDIO_PATH}; max-age=31536000; samesite=lax${location.protocol === "https:" ? "; secure" : ""}`;
  }

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if ((e.metaKey || e.ctrlKey) && e.key.toLowerCase() === "k") {
        e.preventDefault();
        setFinding((v) => !v);
      }
    };
    // Menus close on a click elsewhere and on Escape, like native ones.
    const shut = (e: Event) => {
      if (e instanceof KeyboardEvent && e.key !== "Escape") return;
      document.querySelectorAll<HTMLDetailsElement>(".st-menu[open]").forEach((d) => {
        if (e instanceof KeyboardEvent) d.querySelector("summary")?.focus();
        if (e instanceof KeyboardEvent || !d.contains(e.target as Node)) d.open = false;
      });
    };
    window.addEventListener("keydown", onKey);
    window.addEventListener("keydown", shut);
    window.addEventListener("pointerdown", shut);
    // On short screens the current page can sit below the fold of the menu.
    document.querySelector('.st-navlink[aria-current="page"]')?.scrollIntoView({ block: "nearest" });
    return () => {
      window.removeEventListener("keydown", onKey);
      window.removeEventListener("keydown", shut);
      window.removeEventListener("pointerdown", shut);
    };
  }, []);

  // The phone menu: focus goes in, stays in, and returns to the button.
  useEffect(() => {
    if (!menu) return;
    const box = side.current;
    const back = opener.current;
    const stops = () => [...(box?.querySelectorAll<HTMLElement>("a[href], button") ?? [])].filter((el) => el.offsetParent !== null);
    stops()[0]?.focus();
    const onKey = (e: KeyboardEvent) => {
      if (e.key === "Escape") setMenu(false);
      if (e.key !== "Tab") return;
      const list = stops();
      const edge = e.shiftKey ? list[0] : list.at(-1);
      if (document.activeElement === edge) {
        e.preventDefault();
        (e.shiftKey ? list.at(-1) : list[0])?.focus();
      }
    };
    document.body.style.overflow = "hidden";
    window.addEventListener("keydown", onKey);
    return () => {
      document.body.style.overflow = "";
      window.removeEventListener("keydown", onKey);
      back?.focus();
    };
  }, [menu]);

  async function logout() {
    setLeaving(true);
    const res = await fetch("/api/cms/logout", { method: "POST" }).catch(() => null);
    if (res?.ok) return router.refresh();
    setLeaving(false);
    alert("Could not sign out. Check your connection and try again.");
  }

  const tab = (href: string, label: string, icon: StudioIconName) => (
    <a href={STUDIO_PATH + href} aria-current={current(href)} className="st-tab">
      <Icon name={icon} size={20} />
      {label}
    </a>
  );

  return (
    <div className="st-app">
      <a href="#main" className="st-btn st-btn--primary st-skip">
        Skip to content
      </a>

      {/* Sidebar. Below lg it slides in from the left. */}
      <aside ref={side} id="st-side" className="st-side" data-open={menu} aria-label="Menu">
        <div className="st-brand">
          <a href={STUDIO_PATH} title={mini ? site.name : undefined}>
            {LOGO}
            <span>{site.name}</span>
          </a>
          <button type="button" className="st-navlink st-only-narrow ml-auto w-auto!" onClick={() => setMenu(false)} aria-label="Close menu">
            <Icon name="close" size={20} />
          </button>
        </div>
        <nav aria-label="Studio" className="st-menu-nav">
          {NAV.map((g) => (
            <div key={g.group}>
              <p>{g.group}</p>
              <ul>
                {g.items.map((it) => (
                  <li key={it.href}>
                    <a href={STUDIO_PATH + it.href} aria-current={current(it.href)} title={mini ? it.label : undefined} className="st-navlink">
                      <Icon name={it.icon} size={20} />
                      <span>{it.label}</span>
                    </a>
                  </li>
                ))}
              </ul>
            </div>
          ))}
        </nav>
        <div className="st-side-end st-only-wide">
          <button type="button" className="st-navlink" onClick={() => change({ side: mini ? "open" : "mini" })} aria-expanded={!mini} aria-controls="st-side" aria-label={mini ? "Open the menu" : "Collapse the menu"} title={mini ? "Open the menu" : undefined}>
            <Icon name="side" size={20} />
            <span>Collapse</span>
          </button>
        </div>
      </aside>
      {menu && <div className="st-scrim lg:hidden" onClick={() => setMenu(false)} />}

      <div className="min-w-0">
        <header className="st-bar">
          <button ref={opener} type="button" className="st-iconbtn st-only-narrow" onClick={() => setMenu(true)} aria-label="Open menu" aria-expanded={menu} aria-controls="st-side">
            <Icon name="menu" size={20} />
          </button>
          <a href={STUDIO_PATH} className="st-bar-name st-only-narrow">
            {site.name}
          </a>
          <button type="button" className="st-find" onClick={() => setFinding(true)}>
            <Icon name="search" size={18} />
            <span className="truncate">Find a page or article</span>
            <kbd>⌘K</kbd>
          </button>
          <div className="st-bar-end">
            <details className="st-menu">
              <summary className="st-iconbtn" aria-label="Appearance" title="Appearance">
                <Icon name="look" size={20} />
              </summary>
              <div className="st-pop">
                <p>Theme</p>
                <div className="st-themes" role="group" aria-label="Theme">
                  {THEME_CHOICES.map((c) => (
                    <button key={c.key} type="button" aria-pressed={look.theme === c.key} onClick={() => change({ theme: c.key })}>
                      <Icon name={c.icon} size={18} />
                      {c.label}
                    </button>
                  ))}
                </div>
              </div>
            </details>
            <a href="/" target="_blank" rel="noopener" aria-label="View site" title="View site" className="st-iconbtn">
              <Icon name="external" size={20} />
            </a>
            <button type="button" onClick={logout} disabled={leaving} aria-label="Sign out" title="Sign out" className="st-iconbtn">
              <Icon name="logout" size={20} />
            </button>
          </div>
        </header>
        <main id="main" tabIndex={-1} className="st-page">
          {children}
        </main>
      </div>

      {/* Tab bar (below lg) */}
      <nav aria-label="Shortcuts" className="st-tabs lg:hidden">
        {tab("", "Home", "dashboard")}
        {tab("/articles", "Articles", "articles")}
        <a href={NEW_ARTICLE} className="st-tab st-tab--new">
          <span>
            <Icon name="plus" size={18} />
          </span>
          New
        </a>
        {tab("/media", "Media", "media")}
        <button type="button" className="st-tab" onClick={() => setFinding(true)}>
          <Icon name="search" size={20} />
          Find
        </button>
      </nav>

      <Finder open={finding} onClose={() => setFinding(false)} />
    </div>
  );
}

interface Hit {
  href: string;
  label: string;
  hint: string;
  icon: StudioIconName;
}

/** ⌘K: every Studio page, plus articles by title. */
function Finder({ open, onClose }: { open: boolean; onClose: () => void }) {
  const ref = useRef<HTMLDialogElement>(null);
  const [q, setQ] = useState("");
  const [at, setAt] = useState(0);
  const [articles, setArticles] = useState<Hit[] | null>(null);

  useEffect(() => {
    const d = ref.current;
    if (!d) return;
    if (open && !d.open) {
      setQ("");
      setAt(0);
      d.showModal();
      if (articles === null) {
        cms<{ posts: { id: number; title: string; status: string }[] }>("/api/cms/posts", { action: "list-all" })
          .then((r) => setArticles(r.posts.map((p) => ({ href: `${STUDIO_PATH}/articles/${p.id}`, label: p.title, hint: p.status, icon: "articles" as const }))))
          .catch(() => setArticles([]));
      }
    }
    if (!open && d.open) d.close();
  }, [open, articles]);

  const hits = useMemo(() => {
    const pages: Hit[] = [{ href: NEW_ARTICLE, label: "New article", hint: "", icon: "plus" }, ...LINKS.map((l) => ({ href: STUDIO_PATH + l.href, label: l.label, hint: "", icon: l.icon }))];
    const n = q.trim().toLowerCase();
    if (!n) return pages;
    return [...pages, ...(articles ?? [])].filter((h) => h.label.toLowerCase().includes(n)).slice(0, 30);
  }, [q, articles]);

  function onKeyDown(e: React.KeyboardEvent) {
    if (e.key === "ArrowDown" || e.key === "ArrowUp") {
      e.preventDefault();
      setAt((i) => (hits.length ? (i + (e.key === "ArrowDown" ? 1 : -1) + hits.length) % hits.length : 0));
    } else if (e.key === "Enter" && hits[at]) {
      e.preventDefault();
      location.assign(hits[at].href);
    }
  }

  return (
    <dialog
      ref={ref}
      onClose={onClose}
      onClick={(e) => {
        if (e.target === e.currentTarget) onClose();
      }}
      aria-label="Find a page or article"
      className="st-dialog mx-auto mb-auto mt-[10dvh] w-[calc(100%-2rem)] max-w-[34rem] overflow-hidden p-0"
    >
      <div className="flex max-h-[75dvh] flex-col">
        <div className="flex items-center gap-3 border-b border-line px-5">
          <Icon name="search" size={18} className="text-ink-3" />
          <input
            value={q}
            onChange={(e) => {
              setQ(e.target.value);
              setAt(0);
            }}
            onKeyDown={onKeyDown}
            role="combobox"
            aria-expanded="true"
            aria-controls="st-hits"
            aria-activedescendant={hits[at] ? `st-hit-${at}` : undefined}
            aria-label="Find a page or article"
            placeholder="Find a page or article"
            style={{ outline: "none" }}
            className="min-w-0 flex-1 bg-transparent py-4 text-base text-ink outline-none placeholder:text-ink-3"
          />
          <button type="button" onClick={onClose} aria-label="Close" className="st-iconbtn">
            <Icon name="close" size={18} />
          </button>
        </div>
        <ul id="st-hits" role="listbox" aria-label="Results" className="min-h-0 flex-1 overflow-y-auto p-2">
          {hits.map((h, i) => (
            <li key={h.href} id={`st-hit-${i}`} role="option" aria-selected={i === at}>
              <a href={h.href} tabIndex={-1} aria-current={i === at ? "page" : undefined} onMouseEnter={() => setAt(i)} className="st-hit">
                <Icon name={h.icon} size={18} />
                <span className="min-w-0 flex-1 truncate">{h.label}</span>
                {h.hint && <span className="text-xs font-normal text-ink-3">{h.hint}</span>}
              </a>
            </li>
          ))}
          {!hits.length && <li className="px-3 py-8 text-center text-sm text-ink-3">{articles === null ? "Loading articles…" : "Nothing matches that."}</li>}
        </ul>
      </div>
    </dialog>
  );
}
