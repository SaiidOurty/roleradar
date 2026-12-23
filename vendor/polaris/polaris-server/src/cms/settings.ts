// Everything that differs between sites, read from polaris.config.json. start.mjs checks the file and passes it on
// in POLARIS_SETTINGS; the admin's browser code reads the same settings from a JSON block in the page.
// Client-safe: nothing in here is secret.
import type { Labels } from "./labels";

export interface LanguageSettings {
  code: string;
  name: string;
  locale: string;
  /** Folder of the blog, without a slash at the end: "/blog", "/de/blog". */
  blogPath: string;
  /** Folder of the category pages: "/blog/category". */
  categoryPath: string;
  labels: Partial<Labels>;
}
export interface CategoryText {
  label: string;
  blurb: string;
  seoTitle: string;
  seoDescription: string;
}
export interface Settings {
  site: { name: string; url: string; timeZone: string; trailingSlash: boolean; logo: string; shareImage: string; color: string };
  languages: LanguageSettings[];
  categories: { key: string; text: Record<string, CategoryText> }[];
  author: Record<string, { name: string; bio: string }>;
  /** Pages of the site that posts can link to (Link Genius, IndexNow, the indexing checker). */
  pages: { title: string; url: string; lang: string; keywords: string[] }[];
}

const FALLBACK: Settings = {
  site: { name: "My site", url: "http://localhost:5000", timeZone: "UTC", trailingSlash: false, logo: "", shareImage: "", color: "#7b4dff" },
  languages: [{ code: "en", name: "English", locale: "en-GB", blogPath: "/blog", categoryPath: "/blog/category", labels: {} }],
  categories: [{ key: "news", text: { en: { label: "News", blurb: "", seoTitle: "News", seoDescription: "" } } }],
  author: { en: { name: "My site", bio: "" } },
  pages: [],
};

function read(): Settings {
  const raw = typeof document === "undefined" ? process.env["POLARIS_SETTINGS"] : document.getElementById("polaris-settings")?.textContent;
  return raw ? (JSON.parse(raw) as Settings) : FALLBACK;
}
export const settings = read();
