import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { test } from "node:test";
import { normalise } from "./config.mjs";

const base = { site: { name: "Test", url: "https://example.com" }, categories: [{ key: "news", label: "News" }] };

test("the smallest config gets sensible defaults", () => {
  const c = normalise(base);
  assert.deepEqual(c.languages, [{ code: "en", name: "English", locale: "en", blogPath: "/blog", categoryPath: "/blog/category", labels: {} }]);
  assert.equal(c.author.en.name, "Test");
  assert.equal(c.site.trailingSlash, false);
});
test("a second language gets its own folder and falls back to the first language's texts", () => {
  const c = normalise({ ...base, languages: [{ code: "en" }, { code: "de" }], categories: [{ key: "news", label: { en: "News", de: "Neues" }, description: { en: "All news" } }] });
  assert.equal(c.languages[1].blogPath, "/de/blog");
  assert.equal(c.categories[0].text.de.label, "Neues");
  assert.equal(c.categories[0].text.de.blurb, "All news");
});
test("SITE_URL wins over the file", () => assert.equal(normalise(base, { SITE_URL: "http://localhost:5000/" }).site.url, "http://localhost:5000"));
test("every problem is listed at once", () => {
  assert.throws(
    () => normalise({ site: { url: "example.com" }, languages: [{ code: "english" }, { code: "de", blogPath: "/studio" }], categories: [], pages: [{ title: "x", url: "//evil.com" }] }),
    (e) => ["site.name", "site.url", "languages[0].code", "languages[1].blogPath", "categories needs", "pages[0]"].every((m) => e.message.includes(m)),
  );
});
test("the admin colour has a default and must be a full hex colour", () => {
  assert.equal(normalise(base).site.color, "#7b4dff");
  assert.equal(normalise({ ...base, site: { ...base.site, color: "#1A4FD0" } }).site.color, "#1a4fd0");
  for (const color of ["blue", "#fff", "#1a4fd0;}"]) assert.throws(() => normalise({ ...base, site: { ...base.site, color } }), /site\.color/);
});
test("the label names match the server's own list", () => {
  const list = readFileSync(new URL("../src/cms/labels.ts", import.meta.url), "utf8").match(/interface Labels \{([\s\S]*?)\n\}/)[1];
  for (const [, key] of list.matchAll(/^ {2}(\w+):/gm)) normalise({ ...base, languages: [{ code: "en", labels: { [key]: "x" } }] });
});
