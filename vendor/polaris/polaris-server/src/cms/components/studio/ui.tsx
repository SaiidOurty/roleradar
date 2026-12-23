/**
 * Studio UI kit. The look lives in studio-ui.css (.st-*), colours in studio/theme.ts.
 * Server-safe (no hooks); interactive pieces live in their own client components.
 */
import type { ReactNode } from "react";
import { seoGrade } from "@cms/journal/seo";
import { Icon, type StudioIconName } from "./icons";

/* ── Field classes (use on native elements) ───────────────────────── */
export const inputCls = "st-input";
export const textareaCls = `${inputCls} leading-relaxed`;
export const selectCls = `${inputCls} st-select`;
export const checkboxCls = "size-4 shrink-0 accent-[var(--accent)]";

/* ── Buttons ──────────────────────────────────────────────────────── */
type Variant = "primary" | "outline" | "ghost" | "danger";
export const buttonCls = (variant: Variant = "outline", size: "sm" | "md" = "md") => `st-btn st-btn--${variant}${size === "sm" ? " st-btn--sm" : ""}`;

export function ButtonLink({ href, variant = "outline", size = "md", icon, children, external }: { href: string; variant?: Variant; size?: "sm" | "md"; icon?: StudioIconName; children: ReactNode; external?: boolean }) {
  return (
    <a href={href} className={buttonCls(variant, size)} {...(external ? { target: "_blank", rel: "noopener" } : {})}>
      {icon && <Icon name={icon} size={14} />}
      {children}
    </a>
  );
}

/* ── Page frame ───────────────────────────────────────────────────── */
export function PageHeader({ title, description, actions, meta }: { title: string; description?: ReactNode; actions?: ReactNode; meta?: ReactNode }) {
  return (
    <header className="flex flex-wrap items-end justify-between gap-4 pb-1">
      <div className="min-w-0">
        <h1 className="font-display text-[1.625rem] leading-tight sm:text-[1.875rem]">
          {title}
          {meta != null && <span className="tnum ml-2 text-ink-3">{meta}</span>}
        </h1>
        {description && <p className="mt-1.5 max-w-[70ch] text-[0.9375rem] leading-relaxed text-ink-2">{description}</p>}
      </div>
      {actions && <div className="flex flex-wrap items-center gap-2">{actions}</div>}
    </header>
  );
}

export function Panel({ title, description, actions, children, className = "" }: { title?: ReactNode; description?: ReactNode; actions?: ReactNode; children: ReactNode; className?: string }) {
  return (
    <section className={`min-w-0 st-card ${className}`}>
      {(title || actions) && (
        <div className="st-panel-head">
          <div>
            {title && <h2>{title}</h2>}
            {description && <p className="mt-0.5 max-w-[80ch] text-[0.84375rem] leading-relaxed text-ink-3">{description}</p>}
          </div>
          {actions}
        </div>
      )}
      <div className="st-panel-body">{children}</div>
    </section>
  );
}

/** "All articles →" in the head of a panel. */
export function PanelLink({ href, children }: { href: string; children: ReactNode }) {
  return (
    <a href={href} className="st-link">
      {children}
      <Icon name="arrow" size={16} />
    </a>
  );
}

/* ── Figures ──────────────────────────────────────────────────────── */
type Tone = "neutral" | "good" | "warn" | "bad";
const toneText: Record<Tone, string> = { neutral: "text-ink", good: "text-positive", warn: "text-warn", bad: "text-danger" };

/** Key numbers side by side on one sheet. Holds <Stat> only. */
export function Stats({ children }: { children: ReactNode }) {
  return <div className="st-nums">{children}</div>;
}

export function Stat({ label, value, tone = "neutral", hint, href, active, onClickProps }: { label: string; value: ReactNode; tone?: Tone; hint?: ReactNode; href?: string; active?: boolean; onClickProps?: Record<string, unknown> }) {
  const body = (
    <>
      <span>
        {tone === "warn" && <Icon name="warning" size={14} className="text-warn" />}
        {label}
      </span>
      <b className={toneText[tone]}>{value}</b>
      {hint && <small>{hint}</small>}
    </>
  );
  const cls = `st-num ${active ? "st-num--on" : ""}`;
  if (href) return <a href={href} className={cls}>{body}</a>;
  if (onClickProps) return <button type="button" className={cls} {...onClickProps}>{body}</button>;
  return <div className={cls}>{body}</div>;
}

/** SEO score square: green from 80, amber from 50, red below. */
export function SeoScore({ score, size = "md" }: { score: number; size?: "sm" | "md" }) {
  const g = seoGrade(score);
  return (
    <span title={`SEO score ${score} out of 100`} className={`st-score st-score--${g === "good" || g === "fair" ? g : "bad"} ${size === "md" ? "st-score--md" : ""}`}>
      {score}
      <span className="sr-only"> SEO score</span>
    </span>
  );
}

/** Small label: grey by default, the site's colour for the main state, meaning colours for the rest. */
export function Tag({ children, solid, icon, tone, dot }: { children: ReactNode; solid?: boolean; icon?: StudioIconName; tone?: "danger" | "good" | "info" | "warn" | undefined; dot?: boolean }) {
  const cls = solid ? "st-tag--solid" : tone ? `st-tag--${tone}` : "";
  return (
    <span className={`st-tag ${cls} ${dot ? "st-tag--dot" : ""}`}>
      {icon && <Icon name={icon} size={12} />}
      {children}
    </span>
  );
}

export function StatusTag({ status, publishedAt }: { status: "draft" | "scheduled" | "published"; publishedAt?: string | null }) {
  if (status === "published") return <Tag tone="good" dot>Published</Tag>;
  if (status === "scheduled") {
    const due = publishedAt && Date.parse(publishedAt) <= Date.now();
    return (
      <Tag tone={due ? "good" : "info"} dot>
        {due ? "Live (scheduled)" : `Scheduled${publishedAt ? ` ${new Date(publishedAt).toLocaleDateString("en-GB", { day: "numeric", month: "short" })}` : ""}`}
      </Tag>
    );
  }
  return <Tag dot>Draft</Tag>;
}

/* ── Notices & empty states ───────────────────────────────────────── */
export function Notice({ tone = "info", title, children }: { tone?: "info" | "warn" | "error" | "success"; title?: ReactNode; children?: ReactNode }) {
  return (
    <div role={tone === "error" ? "alert" : "status"} className={`st-note st-note--${tone}`}>
      {title && <p className="mb-1 flex items-center gap-1.5 font-medium text-ink">{tone === "warn" && <Icon name="warning" size={14} />}{title}</p>}
      {children}
    </div>
  );
}

/** A small sculpture for places with nothing in them. */
export const Art = ({ name = "nest" }: { name?: "nest" | "bud" | "letter" | "blossom" }) => <span aria-hidden="true" className={`st-art st-art--${name}`} />;

/** One calm line inside a panel that has nothing to show. */
export function Calm({ art, children }: { art?: "nest" | "bud" | "letter" | "blossom"; children: ReactNode }) {
  return (
    <div className="st-calm">
      <Art {...(art ? { name: art } : {})} />
      <p className="max-w-[40ch] text-[0.9375rem]">{children}</p>
    </div>
  );
}

export function Empty({ title, children, action, art = "nest" }: { title: string; children?: ReactNode; action?: ReactNode; art?: "nest" | "bud" | "letter" | "blossom" }) {
  return (
    <div className="st-card flex flex-col items-center px-6 py-10 text-center">
      <Art name={art} />
      <p className="mt-3 text-lg font-medium tracking-tight">{title}</p>
      {children && <p className="mx-auto mt-1.5 max-w-[48ch] text-[0.9375rem] text-ink-2">{children}</p>}
      {action && <div className="mt-5 flex justify-center">{action}</div>}
    </div>
  );
}

/* ── Formatting ───────────────────────────────────────────────────── */
export function fmtDate(iso: string | null | undefined, withTime = false) {
  if (!iso) return "-";
  return new Date(iso).toLocaleString("en-GB", { day: "numeric", month: "short", year: "numeric", ...(withTime ? { hour: "2-digit", minute: "2-digit" } : {}) });
}

export function timeAgo(iso: string) {
  const s = Math.round((Date.now() - Date.parse(iso)) / 1000);
  if (s < 60) return "just now";
  if (s < 3600) return `${Math.floor(s / 60)}m ago`;
  if (s < 86400) return `${Math.floor(s / 3600)}h ago`;
  if (s < 30 * 86400) return `${Math.floor(s / 86400)}d ago`;
  return fmtDate(iso);
}

export function fmtBytes(n: number) {
  if (n < 1024) return `${n} B`;
  if (n < 1024 * 1024) return `${(n / 1024).toFixed(1)} KB`;
  return `${(n / 1024 / 1024).toFixed(1)} MB`;
}
