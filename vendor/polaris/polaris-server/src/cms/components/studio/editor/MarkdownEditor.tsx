"use client";

import { forwardRef, useImperativeHandle, useMemo, useRef, useState } from "react";
import { renderMarkdown } from "@cms/journal/markdown";
import { Icon, type StudioIconName } from "../icons";

/**
 * Markdown editor: Polaris's toolbar (bold, italic, H2, H3, lists, quote, code, link, image) plus table,
 * divider and image-from-library; Write / Split / Preview; stats strip; ⌘B ⌘I ⌘K shortcuts; Tab indents.
 * Preview uses the same renderer as the live article (src/cms/journal/markdown.ts) and the same
 * stylesheet (src/styles/prose.css), so what you see is what ships. Toolbar extras: chart and code.
 */

export interface MarkdownEditorHandle {
  insertAtCursor(text: string): void;
  focus(): void;
}

type Mode = "write" | "split" | "preview";

interface Props {
  value: string;
  lang?: string;
  onChange(v: string): void;
  onPickImage?(): void;
}

export const MarkdownEditor = forwardRef<MarkdownEditorHandle, Props>(function MarkdownEditor({ value, lang = "en", onChange, onPickImage }, ref) {
  const ta = useRef<HTMLTextAreaElement>(null);
  const [mode, setMode] = useState<Mode>("write");

  /** Replace the selection, then restore a selection range relative to the inserted text. */
  function apply(next: string, selStart: number, selEnd: number) {
    onChange(next);
    requestAnimationFrame(() => {
      const el = ta.current;
      if (!el) return;
      el.focus();
      el.setSelectionRange(selStart, selEnd);
    });
  }

  function wrap(before: string, after = before, placeholder = "text") {
    const el = ta.current!;
    const { selectionStart: s, selectionEnd: e } = el;
    const sel = value.slice(s, e) || placeholder;
    apply(value.slice(0, s) + before + sel + after + value.slice(e), s + before.length, s + before.length + sel.length);
  }

  /** Prefix every selected line (toggles off if all lines already have it). */
  function prefix(p: string | ((i: number) => string)) {
    const el = ta.current!;
    const { selectionStart: s, selectionEnd: e } = el;
    const lineStart = value.lastIndexOf("\n", s - 1) + 1;
    const lineEndIdx = value.indexOf("\n", e);
    const lineEnd = lineEndIdx === -1 ? value.length : lineEndIdx;
    const lines = value.slice(lineStart, lineEnd).split("\n");
    const pre = (i: number) => (typeof p === "string" ? p : p(i));
    const strip = /^(#{1,6} |> |- |\d+\. )/;
    const all = lines.every((l, i) => l.startsWith(pre(i)));
    const out = lines.map((l, i) => (all ? l.slice(pre(i).length) : pre(i) + l.replace(strip, ""))).join("\n");
    apply(value.slice(0, lineStart) + out + value.slice(lineEnd), lineStart, lineStart + out.length);
  }

  function insertBlock(text: string) {
    const el = ta.current!;
    const s = el.selectionStart;
    const before = value.slice(0, s);
    const lead = before.length && !before.endsWith("\n\n") ? (before.endsWith("\n") ? "\n" : "\n\n") : "";
    const insert = `${lead}${text}\n\n`;
    apply(before + insert + value.slice(el.selectionEnd), s + insert.length, s + insert.length);
  }

  function link() {
    const el = ta.current!;
    const { selectionStart: s, selectionEnd: e } = el;
    const sel = value.slice(s, e) || "link text";
    const next = `${value.slice(0, s)}[${sel}](https://)${value.slice(e)}`;
    const urlStart = s + sel.length + 3;
    apply(next, urlStart, urlStart + 8);
  }

  useImperativeHandle(ref, () => ({
    insertAtCursor: (text: string) => insertBlock(text),
    focus: () => ta.current?.focus(),
  }));

  const tools: ({ icon: StudioIconName; label: string; run(): void; key?: string } | "sep")[] = [
    { icon: "bold", label: "Bold (⌘B)", run: () => wrap("**"), key: "b" },
    { icon: "italic", label: "Italic (⌘I)", run: () => wrap("*"), key: "i" },
    "sep",
    { icon: "h2", label: "Heading 2", run: () => prefix("## ") },
    { icon: "h3", label: "Heading 3", run: () => prefix("### ") },
    "sep",
    { icon: "list", label: "Bulleted list", run: () => prefix("- ") },
    { icon: "listOrdered", label: "Numbered list", run: () => prefix((i) => `${i + 1}. `) },
    { icon: "quote", label: "Quote", run: () => prefix("> ") },
    { icon: "code", label: "Inline code", run: () => wrap("`", "`", "code") },
    "sep",
    { icon: "link", label: "Link (⌘K)", run: link, key: "k" },
    { icon: "image", label: "Image from library", run: () => (onPickImage ? onPickImage() : wrap("![", "](https://)", "alt text")) },
    { icon: "table", label: "Table", run: () => insertBlock("| Page | Before | After |\n| --- | ---: | ---: |\n| Home | 2.9 s | 0.8 s |") },
    { icon: "chart", label: "Chart", run: () => insertBlock("```chart\ntype: bar\ntitle: Organic clicks per month\ncaption: Source: Google Search Console\nunit: clicks\n---\nMonth, Clicks\nSep, 120\nOct, 340\nNov, 610\n```") },
    { icon: "codeBlock", label: "Code block", run: () => insertBlock("```ts\n\n```") },
    { icon: "divider", label: "Divider", run: () => insertBlock("---") },
  ];

  function onKeyDown(e: React.KeyboardEvent<HTMLTextAreaElement>) {
    if ((e.metaKey || e.ctrlKey) && !e.shiftKey && !e.altKey) {
      const t = tools.find((x) => x !== "sep" && x.key === e.key.toLowerCase());
      if (t && t !== "sep") {
        e.preventDefault();
        t.run();
      }
    } else if (e.key === "Tab" && !e.shiftKey) {
      e.preventDefault();
      wrap("  ", "", "");
    }
  }

  const stats = useMemo(() => {
    const words = value.trim() ? value.trim().split(/\s+/).length : 0;
    const k = (n: number) => (n >= 1000 ? `${(n / 1000).toFixed(1)}k` : String(n));
    return [
      ["Words", k(words)],
      ["Chars", k(value.length)],
      ["Min", String(Math.max(1, Math.round(words / 200)))],
      ["Para", String(value.split(/\n\s*\n/).filter((b) => b.trim()).length)],
      ["Sent", String((value.match(/[^.!?]*[.!?]+/g) ?? []).length)],
      ["H2", String((value.match(/^## /gm) ?? []).length)],
      ["H3", String((value.match(/^### /gm) ?? []).length)],
    ];
  }, [value]);

  const editor = (
    <textarea
      ref={ta}
      value={value}
      onChange={(e) => onChange(e.target.value)}
      onKeyDown={onKeyDown}
      spellCheck
      placeholder={"Write in Markdown.\n\n## A heading\n\nLink another page like [our services](/services); Link Genius will suggest more.\n\n![Alt text](/media/… \"Caption under the figure\")"}
      aria-label="Article body (Markdown)"
      className="block h-full min-h-[34rem] w-full resize-y bg-raised px-4 py-4 font-mono text-[0.84rem] leading-[1.7] text-ink outline-none placeholder:text-ink-3"
    />
  );
  const html = useMemo(() => (mode === "write" || !value.trim() ? "" : renderMarkdown(value, { lang }).html), [mode, value, lang]);
  const preview = (
    <div className="studio-preview min-h-[34rem] overflow-y-auto px-5 py-6" lang={lang}>
      {html ? <div className="prose-post" dangerouslySetInnerHTML={{ __html: html }} /> : <p className="text-sm">Nothing to preview yet.</p>}
    </div>
  );

  return (
    <div className="overflow-hidden rounded-md border border-line focus-within:border-ink">
      <div className="flex flex-wrap items-center justify-between gap-2 border-b border-line bg-raised px-2 py-1.5">
        <div className="flex flex-wrap items-center" role="toolbar" aria-label="Formatting">
          {tools.map((t, i) =>
            t === "sep" ? (
              <span key={i} aria-hidden className="mx-1 h-5 w-px bg-line" />
            ) : (
              <button
                key={t.label}
                type="button"
                title={t.label}
                aria-label={t.label}
                disabled={mode === "preview"}
                onMouseDown={(e) => e.preventDefault()}
                onClick={t.run}
                className="grid size-8 place-items-center rounded-sm text-ink-2 hover:bg-sunken hover:text-ink disabled:opacity-30"
              >
                <Icon name={t.icon} size={16} />
              </button>
            ),
          )}
        </div>
        <div role="group" aria-label="View" className="flex gap-0.5">
          {(["write", "split", "preview"] as Mode[]).map((m) => (
            <button
              key={m}
              type="button"
              aria-pressed={mode === m}
              onClick={() => setMode(m)}
              className={`rounded-sm px-3 py-1.5 text-[0.8125rem] font-medium capitalize ${mode === m ? "bg-accent-wash text-accent" : "text-ink-2 hover:text-ink"} ${m === "split" ? "hidden xl:block" : ""}`}
            >
              {m}
            </button>
          ))}
        </div>
      </div>

      <div className={mode === "split" ? "grid xl:grid-cols-2 xl:divide-x xl:divide-line" : ""}>
        {mode !== "preview" && editor}
        {mode !== "write" && preview}
      </div>

      <dl className="tnum flex flex-wrap gap-x-5 gap-y-1 border-t border-line bg-raised px-4 py-2 text-[0.72rem] text-ink-3">
        {stats.map(([k, v]) => (
          <div key={k} className="flex gap-1.5">
            <dt>{k}</dt>
            <dd className="text-ink-2">{v}</dd>
          </div>
        ))}
      </dl>
    </div>
  );
});
