"use client";

/**
 * Import from WordPress. The export file is read here in the browser; the server gets one post at a time
 * (and fetches its pictures one by one), so a big site never runs into an upload or time limit, the
 * progress is real, and "Stop" stops after the current post. Running it again continues where it ended.
 */
import { useEffect, useMemo, useRef, useState } from "react";
import { cms } from "@cms/studio/client";
import { BLOG_LANGS, CATEGORIES, DEFAULT_CATEGORY, DEFAULT_LANG, STUDIO_PATH, articleHref, categoryLabel, langName } from "@cms/journal/config";
import { NOT_POSTS, categoryPaths, guessCategories, importable, mergeExports, planImport, readWxr, usedCategories, type CategoryTarget, type ImportPost, type WpExport } from "@cms/journal/wxr";
import type { ImportResult } from "@cms/studio/import.server";
import { Icon } from "../icons";
import { ButtonLink, Notice, PageHeader, Panel, Stat, StatusTag, Tag, buttonCls, checkboxCls, fmtDate, inputCls, selectCls } from "../ui";
import { Segmented } from "../tools/shared";

const API = "/api/cms/import";
const MAX_FILE = 400 * 1024 * 1024;
/** After this many files in a row without any answer, the old site is taken to be offline. */
const GIVE_UP = 6;

type Row = ImportResult & { title: string };
type Phase = "file" | "review" | "running" | "done";
const count = (n: number, one: string, many = `${one}s`) => `${n.toLocaleString("en-GB")} ${n === 1 ? one : many}`;
const message = (e: unknown) => (e instanceof Error ? e.message : "Something went wrong");

function Check({ checked, onChange, label, hint }: { checked: boolean; onChange: (v: boolean) => void; label: string; hint?: string }) {
  return (
    <label className="flex cursor-pointer items-start gap-3 py-1.5">
      <input type="checkbox" checked={checked} onChange={(e) => onChange(e.target.checked)} className={`${checkboxCls} mt-0.5`} />
      <span className="text-sm">
        <span className="font-semibold">{label}</span>
        {hint && <span className="mt-0.5 block text-xs leading-relaxed text-ink-3">{hint}</span>}
      </span>
    </label>
  );
}

export function WordPressImport() {
  const [phase, setPhase] = useState<Phase>("file");
  const [error, setError] = useState("");
  const [reading, setReading] = useState(false);
  const [over, setOver] = useState(false);
  const [wp, setWp] = useState<WpExport | null>(null);
  const [taken, setTaken] = useState<Set<string>>(new Set());
  const [cats, setCats] = useState<Record<string, CategoryTarget>>({});
  const [fallback, setFallback] = useState(DEFAULT_CATEGORY);
  const [lang, setLang] = useState(DEFAULT_LANG);
  const [pages, setPages] = useState(false);
  const [allDrafts, setAllDrafts] = useState(false);
  const [keepAuthors, setKeepAuthors] = useState(true);
  const [copyImages, setCopyImages] = useState(true);
  const [redirects, setRedirects] = useState(true);
  const [replace, setReplace] = useState(false);
  const [imagesFrom, setImagesFrom] = useState("");
  const [off, setOff] = useState<Set<number>>(new Set());
  const [rows, setRows] = useState<Row[]>([]);
  const [now, setNow] = useState({ done: 0, total: 0, title: "", pictures: "" });
  const [filter, setFilter] = useState<"notes" | "all">("all");
  const [moved, setMoved] = useState(0);
  const [stopped, setStopped] = useState(false);
  const [starting, setStarting] = useState(false);
  const stop = useRef(false);
  const fileRef = useRef<HTMLInputElement>(null);
  const top = useRef<HTMLDivElement>(null);

  const options = { lang, categories: cats, fallbackCategory: fallback, allDrafts, pages, keepAuthors };
  // eslint-disable-next-line react-hooks/exhaustive-deps
  const plan = useMemo(() => (wp ? planImport(wp, options) : []), [wp, lang, cats, fallback, allDrafts, pages, keepAuthors]);
  const used = useMemo(() => (wp ? Object.entries(usedCategories(wp)).sort((a, b) => b[1].count - a[1].count) : []), [wp]);
  const isHere = (p: ImportPost) => taken.has(`${p.lang}/${p.slug}`);
  const chosen = plan.filter((p) => !off.has(p.wpId));
  const work = chosen.filter((p) => replace || !isHere(p));
  const here = chosen.filter(isHere).length;
  const pageCount = wp ? importable(wp, true).length - importable(wp, false).length : 0;
  const pictureCount = wp ? wp.items.filter((i) => i.type === "attachment").length : 0;
  const other = useMemo(() => {
    const n: Record<string, number> = {};
    for (const i of wp?.items ?? []) if (i.type !== "post" && i.type !== "page" && !NOT_POSTS.has(i.type)) n[i.type] = (n[i.type] ?? 0) + 1;
    return Object.entries(n);
  }, [wp]);
  const badFrom = imagesFrom.trim() !== "" && !/^https?:\/\/[^\s/]+/i.test(imagesFrom.trim());

  useEffect(() => {
    if (phase !== "running") return;
    const warn = (e: BeforeUnloadEvent) => e.preventDefault();
    addEventListener("beforeunload", warn);
    return () => removeEventListener("beforeunload", warn);
  }, [phase]);
  const go = (p: Phase) => {
    setPhase(p);
    requestAnimationFrame(() => {
      top.current?.focus({ preventScroll: true });
      top.current?.scrollIntoView({ block: "start" });
    });
  };

  async function read(list: FileList | null) {
    const files = [...(list ?? [])];
    if (!files.length) return;
    setError("");
    setReading(true);
    try {
      if (files.some((f) => /\.(zip|gz)$/i.test(f.name))) throw new Error("Unpack the downloaded archive first, then choose the .xml file inside it.");
      if (files.reduce((n, f) => n + f.size, 0) > MAX_FILE) throw new Error("These files are over 400 MB. In WordPress, export a shorter range of dates and import the parts one after another.");
      await new Promise((r) => setTimeout(r, 30)); // let "Reading…" show before a big file blocks the page
      const data = mergeExports(await Promise.all(files.map(async (f) => readWxr(await f.text()))));
      if (!importable(data, true).length) throw new Error("There are no posts in this file. In WordPress, choose “All content” when you export.");
      const r = await cms<{ slugs: string[] }>(API, { action: "taken" });
      setTaken(new Set(r.slugs));
      setCats(guessCategories(data));
      setPages(!importable(data, false).length);
      setOff(new Set());
      setWp(data);
      go("review");
    } catch (e) {
      setError(message(e));
    } finally {
      setReading(false);
      if (fileRef.current) fileRef.current.value = "";
    }
  }

  async function run() {
    if (!wp) return;
    stop.current = false;
    setStopped(false);
    setError("");
    setRows([]);
    setMoved(0);
    setNow({ done: 0, total: work.length, title: "Saving a snapshot of your articles", pictures: "" });
    setStarting(true);
    try {
      await cms(API, { action: "start" });
    } catch (e) {
      setError(message(e));
      return;
    } finally {
      setStarting(false);
    }
    go("running");
    const results: Row[] = [];
    let silent = 0;
    let broken = 0; // requests in a row that failed: the connection or the server is gone
    for (const [n, post] of work.entries()) {
      if (stop.current) break;
      setNow({ done: n, total: work.length, title: post.title, pictures: "" });
      const lost: string[] = [];
      try {
        if (copyImages && silent < GIVE_UP) {
          const { pictures } = await cms<{ pictures: { src: string; alt: string }[] }>(API, { action: "pictures", post });
          let ready = 0;
          const queue = [...pictures];
          const worker = async () => {
            for (let p = queue.shift(); p && silent < GIVE_UP && !stop.current; p = queue.shift()) {
              const r = await cms<{ ok?: boolean; error?: string; down?: boolean }>(API, { action: "picture", ...p, siteUrl: post.siteUrl, from: imagesFrom.trim() }).catch((e) => ({ ok: false, error: message(e), down: false }));
              silent = r.ok ? 0 : r.down ? silent + 1 : silent;
              if (r.error && !lost.includes(r.error)) lost.push(r.error);
              ready++;
              setNow((s) => ({ ...s, pictures: `${ready} of ${count(pictures.length, "picture")}` }));
            }
          };
          await Promise.all([worker(), worker(), worker()]);
          if (stop.current) break; // the post is not saved without its pictures; the next run finishes it
        }
        const r = await cms<ImportResult>(API, { action: "save", post, replace, redirects });
        results.push({ ...r, title: post.title, notes: [...r.notes, ...lost.map((l) => `Pictures: ${l}.`)] });
        broken = 0;
      } catch (e) {
        results.push({ result: "failed", title: post.title, notes: [message(e)] });
        if (++broken === 5) {
          setError("Five posts in a row could not be saved, so the import stopped. Check that you are still signed in and that the server is running, then run it again.");
          stop.current = true;
        }
      }
      setRows([...results]);
    }
    if (redirects && !stop.current) await cms<{ redirects: number }>(API, { action: "categories", list: categoryPaths(wp, options) }).then((r) => setMoved(r.redirects), () => {});
    if (silent >= GIVE_UP) setError("The old site stopped answering, so the remaining pictures were not copied. They still load from their old addresses. When the site is reachable again, run the import once more with “Replace them”.");
    setStopped(stop.current);
    setFilter(results.some((r) => r.notes.length) ? "notes" : "all");
    setNow((s) => ({ ...s, done: results.length }));
    go("done");
  }

  async function again() {
    setError("");
    try {
      const r = await cms<{ slugs: string[] }>(API, { action: "taken" });
      setTaken(new Set(r.slugs));
      go("review");
    } catch (e) {
      setError(message(e));
    }
  }

  const tally = (k: ImportResult["result"]) => rows.filter((r) => r.result === k).length;
  const shown = filter === "all" ? rows : rows.filter((r) => r.notes.length);

  return (
    <div ref={top} tabIndex={-1} className="space-y-6 outline-none! [scroll-margin-top:5rem]">
      <PageHeader title="Import from WordPress" description="Bring your posts, pictures, tags, dates and search texts over from a WordPress site. Old addresses get a redirect to the new ones." />
      {error && <Notice tone="error">{error}</Notice>}

      {phase === "file" && (
        <>
          <Panel title="Choose the export file">
            <div
              className={`rounded-lg border-2 border-dashed px-6 py-12 text-center transition-colors ${over ? "border-[var(--accent)] bg-accent-wash" : "border-line bg-sunken"}`}
              onDragOver={(e) => {
                e.preventDefault();
                setOver(true);
              }}
              onDragLeave={() => setOver(false)}
              onDrop={(e) => {
                e.preventDefault();
                setOver(false);
                void read(e.dataTransfer.files);
              }}
            >
              <input ref={fileRef} id="wp-file" type="file" multiple accept=".xml,text/xml,application/xml,.zip" className="sr-only" tabIndex={-1} aria-label="WordPress export file" onChange={(e) => void read(e.target.files)} />
              <button type="button" className={buttonCls("primary")} disabled={reading} onClick={() => fileRef.current?.click()}>
                <Icon name="upload" size={15} /> {reading ? "Reading the file…" : "Choose file"}
              </button>
              <p className="mt-3 text-sm text-ink-2">or drop it here. If WordPress gave you several files, choose them all.</p>
            </div>
          </Panel>
          <Panel title="How to get the file">
            <ol className="list-decimal space-y-2 pl-5 text-sm leading-relaxed text-ink-2">
              <li>In your WordPress admin, open Tools, then Export.</li>
              <li>Choose “All content” and press “Download Export File”.</li>
              <li>Keep the old site online until the import is done: pictures are copied from it.</li>
            </ol>
            <p className="mt-4 text-sm leading-relaxed text-ink-3">Nothing changes until you press Import on the next screen.</p>
          </Panel>
        </>
      )}

      {phase === "review" && wp && (
        <>
          <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
            <Stat label="Posts" value={importable(wp, false).length} hint={wp.title || wp.url} />
            <Stat label="Pages" value={pageCount} hint={pages ? "Included" : "Not included"} />
            <Stat label="Pictures" value={pictureCount} hint="In the media library" />
            <Stat label="Already here" value={here} hint="Same address as an article" />
          </div>

          <div className="grid items-start gap-6 xl:grid-cols-2">
            <Panel title="What to bring over">
              <Check checked={allDrafts} onChange={setAllDrafts} label="Bring everything in as drafts" hint="Otherwise published, scheduled and draft posts keep their state. Private and password-protected posts always become drafts." />
              {pageCount > 0 && <Check checked={pages} onChange={setPages} label={`Include ${count(pageCount, "page")}`} hint="Pages become articles. Leave this off if your site already has its own pages." />}
              <Check checked={keepAuthors} onChange={setKeepAuthors} label="Keep the author names from WordPress" hint="Otherwise every post gets your site's own byline." />
              <Check checked={redirects} onChange={setRedirects} label="Redirect old addresses" hint="Sends /2019/05/my-post to the new address. It works once this site answers on the old domain." />
              <Check checked={copyImages} onChange={setCopyImages} label="Copy pictures to this site" hint="Otherwise they keep loading from the old site." />
              {copyImages && (
                <label className="mt-3 block">
                  <span className="label">Address of the old site now (only if it moved)</span>
                  <input value={imagesFrom} onChange={(e) => setImagesFrom(e.target.value)} placeholder="https://old.example.com" inputMode="url" aria-invalid={badFrom} className={`${inputCls} mt-1.5`} />
                  <span className={`mt-1.5 block text-xs leading-relaxed ${badFrom ? "text-danger" : "text-ink-3"}`}>{badFrom ? "Start with https://" : `Needed when ${wp.url.replace(/^https?:\/\//, "")} already opens this new site.`}</span>
                </label>
              )}
              {here > 0 && (
                <div className="mt-4">
                  <p className="label mb-1.5">{count(here, "post")} already here</p>
                  <Segmented label="Posts that are already here" value={replace ? "replace" : "keep"} onChange={(v) => setReplace(v === "replace")} options={[{ value: "keep", label: "Leave them" }, { value: "replace", label: "Replace them" }]} />
                  {replace && <p className="mt-1.5 text-xs text-ink-3">A backup of each is kept, so you can go back.</p>}
                </div>
              )}
            </Panel>

            <Panel title="Categories" description="Where each WordPress category goes.">
              <div className="space-y-3">
                {BLOG_LANGS.length > 1 && (
                  <label className="block">
                    <span className="label">Language of the posts</span>
                    <select value={lang} onChange={(e) => setLang(e.target.value)} className={`${selectCls} mt-1.5`}>
                      {BLOG_LANGS.map((l) => <option key={l} value={l}>{langName(l)}</option>)}
                    </select>
                    <span className="mt-1.5 block text-xs text-ink-3">Posts marked with a language by Polylang keep their own.</span>
                  </label>
                )}
                {used.length > 0 && (
                  <ul className="max-h-96 divide-y divide-line overflow-y-auto">
                    {used.map(([slug, c]) => (
                      <li key={slug} className="grid items-center gap-2 py-2.5 sm:grid-cols-[1fr_12rem]">
                        <span className="min-w-0 text-sm [overflow-wrap:anywhere]">
                          <span className="font-semibold">{c.name}</span> <span className="text-ink-3">{count(c.count, "post")}</span>
                        </span>
                        <select aria-label={`Where ${c.name} goes`} value={cats[slug]} onChange={(e) => setCats({ ...cats, [slug]: e.target.value })} className={selectCls}>
                          {CATEGORIES.map((k) => <option key={k.key} value={k.key}>{categoryLabel(k.key)}</option>)}
                          <option value="tag">Keep as a tag</option>
                          <option value="drop">Leave out</option>
                        </select>
                      </li>
                    ))}
                  </ul>
                )}
                <label className="block">
                  <span className="label">Posts without a matching category go to</span>
                  <select value={fallback} onChange={(e) => setFallback(e.target.value)} className={`${selectCls} mt-1.5`}>
                    {CATEGORIES.map((k) => <option key={k.key} value={k.key}>{categoryLabel(k.key)}</option>)}
                  </select>
                </label>
              </div>
            </Panel>
          </div>

          <Panel
            title={`${count(chosen.length, "item")} of ${plan.length.toLocaleString("en-GB")} chosen`}
            actions={<button type="button" className={buttonCls("outline", "sm")} onClick={() => setOff(chosen.length ? new Set(plan.map((p) => p.wpId)) : new Set())}>{chosen.length ? "Choose none" : "Choose all"}</button>}
          >
            <ul className="max-h-[28rem] divide-y divide-line overflow-y-auto">
              {plan.map((p) => (
                <li key={p.wpId}>
                  <label className="flex cursor-pointer items-start gap-3 py-2.5">
                    <input
                      type="checkbox"
                      checked={!off.has(p.wpId)}
                      className={`${checkboxCls} mt-0.5`}
                      onChange={(e) => {
                        const next = new Set(off);
                        if (e.target.checked) next.delete(p.wpId);
                        else next.add(p.wpId);
                        setOff(next);
                      }}
                    />
                    <span className="min-w-0 flex-1">
                      <span className="block text-sm font-semibold [overflow-wrap:anywhere]">{p.title}</span>
                      <span className="block text-xs text-ink-3 [overflow-wrap:anywhere]">{articleHref(p.slug, p.lang)}{p.publishedAt && ` · ${fmtDate(p.publishedAt)}`}</span>
                    </span>
                    <span className="flex shrink-0 flex-col items-end gap-1 sm:flex-row">
                      {isHere(p) && <Tag>Already here</Tag>}
                      {p.type === "page" && <Tag>Page</Tag>}
                      <StatusTag status={p.status} publishedAt={p.publishedAt} />
                    </span>
                  </label>
                </li>
              ))}
            </ul>
            <p className="mt-4 text-xs leading-relaxed text-ink-3">
              Comments, menus, users and theme settings stay in WordPress.
              {other.length > 0 && ` So do these types from plugins: ${other.map(([t, n]) => `${t} (${n})`).join(", ")}.`}
            </p>
          </Panel>

          <div className="flex flex-wrap items-center gap-3">
            <button type="button" className={buttonCls("primary")} disabled={!work.length || badFrom || starting} onClick={() => void run()}>
              Import {count(work.length, "item")}
            </button>
            <button type="button" className={buttonCls("ghost")} onClick={() => { setWp(null); setError(""); go("file"); }}>
              Choose another file
            </button>
            <p className="text-sm text-ink-3">{work.length ? "A backup of all articles is saved first." : "Nothing new to import."}</p>
          </div>
        </>
      )}

      {phase === "running" && (
        <Panel title={`Importing ${count(now.total, "item")}`} actions={<button type="button" className={buttonCls("outline", "sm")} disabled={stop.current} onClick={(e) => { stop.current = true; e.currentTarget.disabled = true; }}>Stop</button>}>
          <progress className="st-progress" value={now.done} max={Math.max(now.total, 1)} aria-label="Import progress" />
          <p className="tnum mt-3 text-sm">
            <span className="font-semibold">{now.done} of {now.total}</span> <span className="text-ink-2 [overflow-wrap:anywhere]">{now.title}</span>
          </p>
          <p className="tnum mt-1 min-h-5 text-xs text-ink-3">{now.pictures}</p>
          <p className="mt-3 text-sm text-ink-3">Keep this page open. If it closes, choose the same file again: posts that are already here are left as they are.</p>
        </Panel>
      )}

      {phase === "done" && (
        <>
          <Notice tone={tally("failed") ? "warn" : "success"} title={stopped ? "The import was stopped" : "The import is finished"}>
            {count(tally("added") + tally("replaced"), "item")} saved.
            {moved > 0 && ` ${count(moved, "category page")} got a redirect.`}
            {stopped && ` ${count(now.total - rows.length, "item")} left. Run it again to continue.`} Search engines were not told: do that from IndexNow when you have checked the posts.
          </Notice>
          <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
            <Stat label="Added" value={tally("added")} />
            <Stat label="Replaced" value={tally("replaced")} />
            <Stat label="Left as they were" value={tally("skipped")} />
            <Stat label="Failed" value={tally("failed")} tone={tally("failed") ? "bad" : "neutral"} />
          </div>
          <Panel
            title="Report"
            actions={<Segmented label="Show" value={filter} onChange={setFilter} options={[{ value: "notes", label: `To check (${rows.filter((r) => r.notes.length).length})` }, { value: "all", label: "All" }]} />}
          >
            {!shown.length ? (
              <p className="py-2 text-sm text-ink-3">Nothing to check.</p>
            ) : (
              <ul className="divide-y divide-line">
                {shown.map((r, i) => (
                  <li key={i} className="flex items-start gap-3 py-3">
                    <div className="min-w-0 flex-1">
                      <p className="text-sm font-semibold [overflow-wrap:anywhere]">{r.id ? <a className="hover:underline" href={`${STUDIO_PATH}/articles/${r.id}`} target="_blank" rel="noopener">{r.title}</a> : r.title}</p>
                      {r.notes.length > 0 && (
                        <ul className="mt-1 space-y-0.5 text-xs leading-relaxed text-ink-2 [overflow-wrap:anywhere]">
                          {r.notes.map((n) => <li key={n}>{n}</li>)}
                        </ul>
                      )}
                    </div>
                    {r.result === "failed" ? <Tag tone="danger">Failed</Tag> : r.result === "skipped" ? <Tag>Left as it was</Tag> : <StatusTag status={r.status as "draft"} />}
                  </li>
                ))}
              </ul>
            )}
          </Panel>
          <div className="flex flex-wrap items-center gap-3">
            <ButtonLink href={`${STUDIO_PATH}/articles`} variant="primary">See the articles</ButtonLink>
            <button type="button" className={buttonCls("outline")} onClick={() => void again()}>Run it again</button>
          </div>
        </>
      )}
    </div>
  );
}
