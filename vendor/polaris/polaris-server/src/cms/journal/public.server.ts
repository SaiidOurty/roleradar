import { getLiveSummaries } from "./articles.server";
import type { BlogLang } from "./config";

export const PAGE_SIZE = 12;

/** `?page=` → a page number ≥ 1 (anything else is page 1). */
export function parsePage(v: string | null | undefined) {
  const n = Number(v);
  return Number.isInteger(n) && n >= 1 ? n : 1;
}

export function paginate<T>(items: T[], page: number, size = PAGE_SIZE) {
  const totalPages = Math.max(1, Math.ceil(items.length / size));
  const current = Math.min(page, totalPages);
  return { items: items.slice((current - 1) * size, current * size), page: current, totalPages, total: items.length };
}

export async function getSummariesInCategory(key: string, lang: BlogLang) {
  return (await getLiveSummaries(lang)).filter((a) => a.categories.includes(key));
}

/** Root-relative media (e.g. /media/12/x.webp) → absolute, for JSON-LD, OG and RSS. */
export function absoluteUrl(src: string, base: string) {
  if (!src) return "";
  if (/^https?:\/\//i.test(src)) return src;
  return `${base}${src.startsWith("/") ? "" : "/"}${src}`;
}
