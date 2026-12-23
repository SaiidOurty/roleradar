import type { ArticleSummary } from "@cms/journal/types";
import { DEFAULT_LANG, langLocale, type BlogLang } from "@cms/journal/config";
import { settings } from "@cms/settings";

const format = (iso: string, lang: BlogLang, month: "long" | "short") =>
  new Intl.DateTimeFormat(langLocale(lang), { year: "numeric", month, day: "numeric", timeZone: settings.site.timeZone }).format(new Date(iso));
export const formatLongDate = (iso: string, lang: BlogLang = DEFAULT_LANG) => format(iso, lang, "long");
export const formatShortDate = (iso: string, lang: BlogLang = DEFAULT_LANG) => format(iso, lang, "short");

/** The date readers see: go-live time, falling back to creation (a published row can have no publishedAt). */
export const displayDate = (a: Pick<ArticleSummary, "publishedAt" | "createdAt">) => a.publishedAt ?? a.createdAt;

/** "Updated" only when the edit is more than a day after publishing. */
export function updatedAfterPublish(a: Pick<ArticleSummary, "publishedAt" | "createdAt" | "updatedAt">) {
  return Date.parse(a.updatedAt) - Date.parse(displayDate(a)) > 86_400_000;
}
