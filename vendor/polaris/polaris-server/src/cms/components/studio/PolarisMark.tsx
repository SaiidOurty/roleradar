/** The Polaris CMS mark: a four-point north star with a violet centre on a thin orbit ring.
 *  Inline SVG in currentColor, so it follows the admin's light and dark themes (presentation
 *  attributes only: the CSP is style-src 'self'). The public site draws the same mark in 3D
 *  (src/scripts/icons-gl.ts, "polaris") with an SVG fallback (src/components/service-icons.ts). */
export function PolarisMark({ size = 26, className = "" }: { size?: number; className?: string }) {
  return (
    <svg width={size} height={size} viewBox="0 0 32 32" fill="none" aria-hidden="true" focusable="false" className={className}>
      <ellipse cx="16" cy="16" rx="14.2" ry="4.8" transform="rotate(-18 16 16)" stroke="currentColor" strokeOpacity=".45" strokeWidth="1.2" />
      <path d="M16 2.2L18.1 13.9L26.4 16L18.1 18.1L16 29.8L13.9 18.1L5.6 16L13.9 13.9Z" fill="currentColor" />
      <circle cx="16" cy="16" r="3.6" fill="#7B4DFF" fillOpacity=".28" />
      <circle cx="16" cy="16" r="2.1" fill="#7B4DFF" />
    </svg>
  );
}

/** Brand line used in the admin header, the mobile top bar and the sign-in card. */
export function PolarisBrand({ site, large = false }: { site: string; large?: boolean }) {
  return (
    <span className="inline-flex items-center gap-2.5">
      <PolarisMark size={large ? 32 : 26} className="shrink-0 text-ink" />
      <span className="grid leading-none">
        <span className={`font-display ${large ? "text-[1.6rem]" : "text-[1.1rem]"} leading-none`}>Polaris CMS</span>
        <span className="mt-1 font-mono text-[0.625rem] uppercase tracking-[0.08em] text-ink-3">{site}</span>
      </span>
    </span>
  );
}
