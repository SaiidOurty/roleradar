// Reads polaris.config.json, checks it and fills in what was left out. Throws one error that lists every problem.
import { readFileSync } from "node:fs";

const LABELS = ["blog", "inShort", "onThisPage", "related", "readMore", "minutes", "updated", "by", "newer", "older", "allPosts", "noPosts", "unavailable", "linkToSection", "table", "chart", "chartData", "chartError", "footnotes", "backToContent"];
const PATH = /^(\/[a-z0-9][a-z0-9-]*)+$/;
const RESERVED = /^\/(studio|api|media|_polaris)(\/|$)/;
const obj = (v) => (v && typeof v === "object" && !Array.isArray(v) ? v : {});

export function loadConfig(file, env = process.env) {
  let raw;
  try {
    raw = readFileSync(file, "utf8");
  } catch {
    throw new Error(`Cannot read ${file}. Set POLARIS_CONFIG to the path of your polaris.config.json.`);
  }
  try {
    return normalise(JSON.parse(raw), env);
  } catch (e) {
    throw new Error(e instanceof SyntaxError ? `${file} is not valid JSON: ${e.message}` : `${file}: ${e.message}`);
  }
}

export function normalise(input, env = {}) {
  const problems = [];
  const bad = (m) => void problems.push(m);
  const c = obj(input);
  const s = obj(c.site);

  const name = String(s.name ?? "").trim();
  if (!name) bad("site.name is missing");
  let url = "";
  try {
    const u = new URL(env.SITE_URL || s.url);
    if (!/^https?:$/.test(u.protocol) || u.pathname !== "/" || u.search || u.hash) throw new Error();
    url = u.origin;
  } catch {
    bad('site.url must be the address of the site without a path, for example "https://example.com"');
  }
  const timeZone = String(s.timeZone ?? "UTC");
  try {
    new Intl.DateTimeFormat("en", { timeZone });
  } catch {
    bad(`site.timeZone "${timeZone}" is unknown; use a name like "Europe/London"`);
  }

  const color = String(s.color ?? "#7b4dff").toLowerCase();
  if (!/^#[0-9a-f]{6}$/.test(color)) bad('site.color must be a six-digit colour such as "#7b4dff"');

  const languages = (Array.isArray(c.languages) && c.languages.length ? c.languages : [{ code: "en", name: "English" }]).map((l, i) => {
    const code = String(obj(l).code ?? "");
    if (!/^[a-z]{2}(-[A-Za-z]{2,4})?$/.test(code)) bad(`languages[${i}].code must look like "en" or "pt-BR"`);
    const blogPath = String(l.blogPath ?? (i ? `/${code.toLowerCase()}/blog` : "/blog"));
    const categoryPath = String(l.categoryPath ?? `${blogPath}/category`);
    for (const [k, p] of [["blogPath", blogPath], ["categoryPath", categoryPath]]) {
      if (!PATH.test(p)) bad(`languages[${i}].${k} must look like "/blog": lower case, no slash at the end`);
      else if (RESERVED.test(p)) bad(`languages[${i}].${k} is used by the CMS itself: ${p}`);
    }
    const locale = String(l.locale ?? code);
    try {
      new Intl.DateTimeFormat(locale);
    } catch {
      bad(`languages[${i}].locale "${locale}" is unknown`);
    }
    const labels = Object.fromEntries(Object.entries(obj(l.labels)).map(([k, v]) => (LABELS.includes(k) || bad(`languages[${i}].labels.${k} is not a known label; use: ${LABELS.join(", ")}`), [k, String(v)])));
    return { code, name: String(l.name ?? code.toUpperCase()), locale, blogPath, categoryPath, labels };
  });
  const codes = languages.map((l) => l.code);
  if (new Set(codes).size !== codes.length) bad("languages: every code can be used once");
  const paths = languages.flatMap((l) => [l.blogPath, l.categoryPath]);
  if (new Set(paths).size !== paths.length) bad("languages: every blogPath and categoryPath must be different");

  /** A text is one string for every language, or { "en": "…", "de": "…" }. */
  const text = (v, lang) => String((v && typeof v === "object" ? (v[lang] ?? v[codes[0]]) : v) ?? "").trim();

  const categories = (Array.isArray(c.categories) ? c.categories : []).map((k, i) => {
    const key = String(obj(k).key ?? "");
    if (!/^[a-z0-9][a-z0-9-]{0,39}$/.test(key)) bad(`categories[${i}].key must be lower-case letters, digits and hyphens, up to 40`);
    if (!text(k.label, codes[0])) bad(`categories[${i}].label is missing`);
    return { key, text: Object.fromEntries(codes.map((l) => [l, { label: text(k.label, l), blurb: text(k.description, l), seoTitle: text(k.seoTitle, l), seoDescription: text(k.seoDescription, l) }])) };
  });
  if (!categories.length) bad("categories needs at least one entry");
  if (new Set(categories.map((k) => k.key)).size !== categories.length) bad("categories: every key can be used once");

  const a = obj(c.author);
  const author = Object.fromEntries(codes.map((l) => [l, { name: text(a.name, l) || name, bio: text(a.bio, l) }]));

  const pages = (Array.isArray(c.pages) ? c.pages : []).map((p, i) => {
    const lang = String(obj(p).lang ?? codes[0]);
    if (!codes.includes(lang)) bad(`pages[${i}].lang is not one of: ${codes.join(", ")}`);
    if (!p.title || !/^\/(?!\/)/.test(p.url ?? "")) bad(`pages[${i}] needs a title and a url that starts with /`);
    return { title: String(p.title), url: String(p.url), lang, keywords: (Array.isArray(p.keywords) ? p.keywords : []).map(String) };
  });

  if (problems.length) throw new Error(`\n- ${problems.join("\n- ")}`);
  return { site: { name, url, timeZone, trailingSlash: s.trailingSlash === true, logo: String(s.logo ?? ""), shareImage: String(s.shareImage ?? ""), color }, languages, categories, author, pages };
}
