/** Extra 24px line icons for the tool screens (same drawing rules as ../icons.tsx). */
const PATHS = {
  house: "M4 10.5 12 4l8 6.5V20H4zM9.5 20v-6h5v6",
  page: "M6 3h8l4 4v14H6zM14 3v4h4",
  folder: "M3 6h6l2 2h10v11H3z",
  arrowRight: "M5 12h14M13 6l6 6-6 6",
  arrowLeft: "M19 12H5M11 6l-6 6 6 6",
  globe: "M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18zM3 12h18M12 3c2.5 2.5 3.5 5.5 3.5 9s-1 6.5-3.5 9c-2.5-2.5-3.5-5.5-3.5-9s1-6.5 3.5-9z",
  code: "M9 8l-4 4 4 4M15 8l4 4-4 4",
} as const;

export type ToolIconName = keyof typeof PATHS;

export function ToolIcon({ name, size = 16, className = "" }: { name: ToolIconName; size?: number; className?: string }) {
  return (
    <svg aria-hidden width={size} height={size} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={1.5} strokeLinecap="round" strokeLinejoin="round" className={`shrink-0 ${className}`}>
      <path d={PATHS[name]} />
    </svg>
  );
}
