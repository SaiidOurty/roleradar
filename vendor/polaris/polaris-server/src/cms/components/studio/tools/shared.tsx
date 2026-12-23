"use client";

/**
 * Client pieces shared by the Studio tool screens: copy-to-clipboard, toasts, a modal on the native
 * <dialog>, segmented controls, filter chips, inline confirm and a search field. Same tokens as the kit.
 */
import { createContext, useCallback, useContext, useEffect, useRef, useState, type ReactNode } from "react";
import { Icon, type StudioIconName } from "../icons";
import { buttonCls, inputCls, selectCls } from "../ui";

/** The kit select without its full width, for toolbars. */
export const selectInlineCls = `${selectCls} w-auto`;

/* ── Clipboard ─────────────────────────────────────────────────────── */

/** `copy(text, key)` writes to the clipboard; `copied === key` for 1.5s afterwards. */
export function useCopy(ms = 1500) {
  const [copied, setCopied] = useState<string | null>(null);
  const timer = useRef<ReturnType<typeof setTimeout> | null>(null);
  const copy = useCallback(
    async (text: string, key: string = text) => {
      try {
        await navigator.clipboard.writeText(text);
      } catch {
        // Fallback for non-secure contexts.
        const ta = document.createElement("textarea");
        ta.value = text;
        ta.style.position = "fixed";
        ta.style.opacity = "0";
        document.body.appendChild(ta);
        ta.select();
        document.execCommand("copy");
        ta.remove();
      }
      setCopied(key);
      if (timer.current) clearTimeout(timer.current);
      timer.current = setTimeout(() => setCopied(null), ms);
    },
    [ms],
  );
  useEffect(() => () => void (timer.current && clearTimeout(timer.current)), []);
  return { copied, copy };
}

/* ── Toasts ────────────────────────────────────────────────────────── */

type Toast = { id: number; tone: "success" | "error"; text: string };
const ToastCtx = createContext<(tone: Toast["tone"], text: string) => void>(() => {});
export const useToast = () => useContext(ToastCtx);

export function ToastProvider({ children }: { children: ReactNode }) {
  const [toasts, setToasts] = useState<Toast[]>([]);
  const push = useCallback((tone: Toast["tone"], text: string) => {
    const id = Date.now() + Math.random();
    setToasts((t) => [...t, { id, tone, text }]);
    setTimeout(() => setToasts((t) => t.filter((x) => x.id !== id)), 4000);
  }, []);
  return (
    <ToastCtx.Provider value={push}>
      {children}
      <div aria-live="polite" className="pointer-events-none fixed right-4 top-4 z-50 flex w-[min(22rem,calc(100%-2rem))] flex-col gap-2">
        {toasts.map((t) => (
          <div
            key={t.id}
            role={t.tone === "error" ? "alert" : "status"}
            className={`pointer-events-auto flex items-start gap-2 st-card px-4 py-3 text-sm shadow-soft ${t.tone === "error" ? "text-danger" : "text-ink"}`}
          >
            <Icon name={t.tone === "error" ? "warning" : "check"} size={15} className={`mt-0.5 ${t.tone === "error" ? "" : "text-positive"}`} />
            <span className="min-w-0 flex-1">{t.text}</span>
            <button type="button" aria-label="Dismiss" className="text-ink-3 hover:text-ink" onClick={() => setToasts((x) => x.filter((y) => y.id !== t.id))}>
              <Icon name="close" size={14} />
            </button>
          </div>
        ))}
      </div>
    </ToastCtx.Provider>
  );
}

/* ── Modal (native dialog, overlay backdrop, rounded sheet) ─ */

export function Modal({
  open,
  onClose,
  title,
  children,
  footer,
  size = "md",
}: {
  open: boolean;
  onClose: () => void;
  title: ReactNode;
  children: ReactNode;
  footer?: ReactNode;
  size?: "sm" | "md" | "lg";
}) {
  const ref = useRef<HTMLDialogElement>(null);
  useEffect(() => {
    const d = ref.current;
    if (!d) return;
    if (open && !d.open) d.showModal();
    if (!open && d.open) d.close();
  }, [open]);
  const width = { sm: "max-w-[440px]", md: "max-w-[640px]", lg: "max-w-[960px]" }[size];
  return (
    <dialog
      ref={ref}
      onClose={onClose}
      onClick={(e) => {
        if (e.target === e.currentTarget) onClose();
      }}
      className={`m-auto max-h-[min(88dvh,820px)] w-[calc(100%-2rem)] ${width} overflow-hidden st-dialog p-0`}
    >
      {open && (
        <div className="flex max-h-[min(88dvh,820px)] flex-col">
          <div className="flex items-center justify-between gap-3 px-6 pb-1 pt-5">
            <h2 className="min-w-0 truncate font-display text-xl">{title}</h2>
            <button type="button" onClick={onClose} aria-label="Close" className="st-iconbtn">
              <Icon name="close" size={18} />
            </button>
          </div>
          <div className="min-h-0 flex-1 overflow-y-auto overscroll-contain px-6 py-4">{children}</div>
          {footer && <div className="flex flex-wrap items-center justify-end gap-2 px-6 pb-5 pt-2">{footer}</div>}
        </div>
      )}
    </dialog>
  );
}

/* ── Segmented control ─────────────────────────────────────────────── */

export function Segmented<T extends string>({
  value,
  onChange,
  options,
  label,
}: {
  value: T;
  onChange: (v: T) => void;
  options: { value: T; label: ReactNode; icon?: StudioIconName }[];
  label: string;
}) {
  return (
    <div role="group" aria-label={label} className="st-seg">
      {options.map((o) => (
        <button
          key={o.value}
          type="button"
          aria-pressed={value === o.value}
          onClick={() => onChange(o.value)}
        >
          {o.icon && <Icon name={o.icon} size={14} />}
          {o.label}
        </button>
      ))}
    </div>
  );
}

/* ── Filter chip (pill) ────────────────────────────────────────────── */

export function Chip({ active, onClick, children, count }: { active: boolean; onClick: () => void; children: ReactNode; count?: number }) {
  return (
    <button
      type="button"
      aria-pressed={active}
      onClick={onClick}
      className={`inline-flex min-h-9 items-center gap-1.5 rounded-sm border px-3 text-[0.875rem] font-medium transition-colors ${
        active ? "border-transparent bg-accent-wash text-accent" : "border-line bg-raised text-ink-2 hover:border-line-strong hover:text-ink"
      }`}
    >
      {children}
      {count != null && <span className={`tnum ${active ? "opacity-70" : "text-ink-3"}`}>{count}</span>}
    </button>
  );
}

/* ── Inline confirm (trash → Confirm / Cancel) ─────────────────────── */

export function ConfirmButton({
  onConfirm,
  label = "Delete",
  confirmLabel = "Confirm",
  icon = "trash",
  busy,
  iconOnly = true,
}: {
  onConfirm: () => void | Promise<void>;
  label?: string;
  confirmLabel?: string;
  icon?: StudioIconName;
  busy?: boolean;
  iconOnly?: boolean;
}) {
  const [armed, setArmed] = useState(false);
  useEffect(() => {
    if (!armed) return;
    const t = setTimeout(() => setArmed(false), 5000);
    return () => clearTimeout(t);
  }, [armed]);
  if (armed)
    return (
      <span className="inline-flex items-center gap-1">
        <button
          type="button"
          disabled={busy}
          className={buttonCls("danger", "sm")}
          onClick={async () => {
            await onConfirm();
            setArmed(false);
          }}
        >
          {busy ? "Working…" : confirmLabel}
        </button>
        <button type="button" className={buttonCls("ghost", "sm")} onClick={() => setArmed(false)}>
          Cancel
        </button>
      </span>
    );
  return (
    <button
      type="button"
      onClick={() => setArmed(true)}
      aria-label={label}
      title={label}
      className={iconOnly ? "st-iconbtn st-iconbtn--danger" : buttonCls("danger", "sm")}
    >
      <Icon name={icon} size={15} />
      {!iconOnly && label}
    </button>
  );
}

/* ── Icon button ───────────────────────────────────────────────────── */

export function IconButton({
  icon,
  label,
  onClick,
  href,
  disabled,
  spin,
}: {
  icon: StudioIconName;
  label: string;
  onClick?: () => void;
  href?: string;
  disabled?: boolean;
  spin?: boolean;
}) {
  const cls = "st-iconbtn";
  const inner = <Icon name={icon} size={15} className={spin ? "animate-spin" : ""} />;
  if (href)
    return (
      <a href={href} target="_blank" rel="noopener noreferrer" aria-label={label} title={label} className={cls}>
        {inner}
      </a>
    );
  return (
    <button type="button" onClick={onClick} disabled={disabled} aria-label={label} title={label} className={cls}>
      {inner}
    </button>
  );
}

/* ── Search field ──────────────────────────────────────────────────── */

export function SearchField({ value, onChange, placeholder, label = "Search", className = "" }: { value: string; onChange: (v: string) => void; placeholder?: string; label?: string; className?: string }) {
  return (
    <label className={`relative block ${className}`}>
      <span className="sr-only">{label}</span>
      <Icon name="search" size={15} className="pointer-events-none absolute left-3 top-1/2 -translate-y-1/2 text-ink-3" />
      <input type="search" value={value} onChange={(e) => onChange(e.target.value)} placeholder={placeholder} className={`${inputCls} pl-10`} />
    </label>
  );
}

/** Small spinner made from the refresh icon. */
export function Spinner({ size = 14 }: { size?: number }) {
  return <Icon name="refresh" size={size} className="animate-spin text-ink-3" />;
}
