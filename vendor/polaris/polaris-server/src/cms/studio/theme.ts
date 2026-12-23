/**
 * Colours of the Polaris admin, worked out from ONE brand colour per site (BRAND_COLOR in shell-config).
 * The default is the violet of scentro.pl. For any other colour the soft greys turn to that hue and the
 * fill, tint and text shades are moved until they are readable, in light and in dark.
 */
export const DEFAULT_BRAND = "#7b4dff";
export const THEMES = ["light", "dark", "system"] as const;
export type StudioTheme = (typeof THEMES)[number];
export interface StudioLook { theme: StudioTheme; side: "open" | "mini" }
export const LOOK_COOKIE = "studio_look";

/** The saved look, from the cookie "dark.mini". Anything else gives the default. */
export function readLook(value: string | undefined | null): StudioLook {
  const [theme, side] = (value ?? "").split(".");
  return { theme: THEMES.includes(theme as StudioTheme) ? (theme as StudioTheme) : "light", side: side === "mini" ? "mini" : "open" };
}

/* ── Colour steps ─────────────────────────────────────────────────── */
const rgb = (h: string) => [1, 3, 5].map((i) => parseInt(h.slice(i, i + 2), 16));
const hex = (c: number[]) => `#${c.map((x) => Math.round(Math.max(0, Math.min(255, x))).toString(16).padStart(2, "0")).join("")}`;
const mix = (a: string, b: string, t: number) => { const to = rgb(b); return hex(rgb(a).map((x, i) => x + (to[i]! - x) * t)); };
const lin = (x: number) => (x <= 0.04045 ? x / 12.92 : ((x + 0.055) / 1.055) ** 2.4);
const gam = (x: number) => (x <= 0.0031308 ? 12.92 * x : 1.055 * x ** (1 / 2.4) - 0.055);
const lum = (h: string) => { const [r, g, b] = rgb(h).map((x) => lin(x / 255)); return 0.2126 * r! + 0.7152 * g! + 0.0722 * b!; };
export const contrast = (a: string, b: string) => { const [x, y] = [lum(a), lum(b)].sort((p, q) => q - p); return (x! + 0.05) / (y! + 0.05); };
/** Moves a colour towards black or white in small steps until it passes. */
const push = (h: string, to: string, ok: (c: string) => boolean) => { let c = h; for (let i = 1; i <= 50 && !ok(c); i++) c = mix(h, to, i / 50); return c; };

function toLch(h: string) {
  const [r, g, b] = rgb(h).map((x) => lin(x / 255)) as [number, number, number];
  const l = Math.cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b), m = Math.cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b), s = Math.cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
  const A = 1.9779984951 * l - 2.428592205 * m + 0.4505937099 * s, B = 0.0259040371 * l + 0.7827717662 * m - 0.808675766 * s;
  return { L: 0.2104542553 * l + 0.793617785 * m - 0.0040720468 * s, C: Math.hypot(A, B), H: Math.atan2(B, A) };
}
function fromLch(L: number, C: number, H: number) {
  const A = C * Math.cos(H), B = C * Math.sin(H);
  const l = (L + 0.3963377774 * A + 0.2158037573 * B) ** 3, m = (L - 0.1055613458 * A - 0.0638541728 * B) ** 3, s = (L - 0.0894841775 * A - 1.291485548 * B) ** 3;
  return hex([4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s, -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s, -0.0041960863 * l - 0.7034186147 * m + 1.707614701 * s].map((x) => 255 * gam(Math.max(0, Math.min(1, x)))));
}

/* ── Tokens ───────────────────────────────────────────────────────── */
/** Greys of the default look: [light, dark]. */
const NEUTRAL = {
  bg: ["#f8f6fa", "#17101f"], "bg-2": ["#f1edf5", "#2a2036"], card: ["#ffffff", "#1e1628"], "card-2": ["#faf8fc", "#241b30"],
  line: ["#e6e0ea", "#352a43"], "line-2": ["#cdc3d6", "#51425f"], text: ["#17101f", "#fff8ee"], "text-2": ["#4b4356", "#d5cbde"], "text-3": ["#645c6e", "#b6abc4"],
  mark: ["#9c8dae", "#8d7f9d"], side: ["#17101f", "#120c19"], "side-line": ["#51425f", "#51425f"], "side-text": ["#d5cbde", "#d5cbde"], "side-quiet": ["#a89cb7", "#a89cb7"],
} as const;
/** Meaning colours never follow the brand. */
const STATUS = {
  red: ["#b0233a", "#ff9aa9"], "red-soft": ["#fce9ec", "#451c2a"], ok: ["#1c6b45", "#7fd3a5"], "ok-soft": ["#e4f3ea", "#173528"],
  warn: ["#7d5700", "#f0c768"], "warn-soft": ["#fbf1d3", "#3d2f12"], info: ["#1f5fa8", "#92c3fa"], "info-soft": ["#e5f0fb", "#1a2f4a"],
} as const;

export function studioTokens(brand: string) {
  const base = toLch(DEFAULT_BRAND), own = toLch(brand);
  const turn = own.H - base.H, calm = brand === DEFAULT_BRAND ? 1 : Math.min(1, own.C / 0.1) * 0.8;
  const tint = (h: string) => { if (brand === DEFAULT_BRAND || h === "#ffffff" || h === "#fff8ee") return h; const c = toLch(h); return fromLch(c.L, c.C * calm, c.H + turn); };
  const n = Object.fromEntries(Object.entries(NEUTRAL).map(([k, [l, d]]) => [k, [tint(l), tint(d)]])) as Record<keyof typeof NEUTRAL, [string, string]>;
  const accent = (i: 0 | 1) => {
    const surface = n.card[i], ink = n.text[0], away = i ? "#ffffff" : "#000000";
    // A bright brand (lime, orange, gold) keeps its colour and carries dark text; a deep one carries white.
    let fill = i ? push(brand, away, (c) => contrast(c, n.side[1]) >= 3 && contrast(c, surface) >= 2.6) : brand;
    let on = contrast(fill, "#ffffff") >= 4.5 ? "#ffffff" : contrast(fill, ink) >= 5.5 ? ink : "";
    if (!on) { fill = push(fill, "#000000", (c) => contrast(c, "#ffffff") >= 4.5); on = "#ffffff"; }
    const soft = mix(surface, fill, i ? 0.2 : 0.1);
    const text = push(brand, away, (c) => [surface, n.bg[i], n["bg-2"][i], soft].every((g) => contrast(c, g) >= 4.6));
    return { fill, on, soft, text };
  };
  return { neutral: n, light: accent(0), dark: accent(1) };
}

/** The whole palette as one style block. `light-dark()` follows data-theme, so switching needs no reload. */
export function studioThemeCss(brandColor: string) {
  const brand = /^#[0-9a-f]{6}$/i.test(brandColor) ? brandColor.toLowerCase() : DEFAULT_BRAND;
  const { neutral, light, dark } = studioTokens(brand);
  const pair = (k: string, l: string, d: string) => `--${k}:light-dark(${l},${d});`;
  return `:root{${[...Object.entries(neutral), ...Object.entries(STATUS)].map(([k, [l, d]]) => pair(k, l, d)).join("")}${pair("accent", light.fill, dark.fill)}${pair("on-accent", light.on, dark.on)}${pair("accent-soft", light.soft, dark.soft)}${pair("accent-ink", light.text, dark.text)}${pair("accent-edge", light.text, dark.text)}--side-on:${dark.fill};--side-on-text:${dark.on};--side-mark:${dark.text};--art:${mix(brand, "#8a8a8a", 0.4)};--torn:${brand === DEFAULT_BRAND ? "#bcd9f7" : mix("#ffffff", brand, 0.24)};--art-blend:${brand === DEFAULT_BRAND ? "normal" : "luminosity"};--art-grey:${brand === DEFAULT_BRAND ? 0 : 1}}`;
}
