// Round 4, PR 13: wwwroot/js/compare.js run against a stand-in page and localStorage, as CI does: node tests/js/compare.test.mjs
// The xUnit tests check the markup the script reads; this checks what the script does with it.
import fs from "fs"; import vm from "vm";
const src = fs.readFileSync(process.argv[2] ?? new URL("../../src/RoleRadar.Web/wwwroot/js/compare.js", import.meta.url), "utf8");
function run(page, saved) {
  const store = { "roleradar.compare": JSON.stringify(saved) };
  let replaced = null;
  const el = (data) => ({ dataset: data, hidden: true, href: "", textContent: "", setAttribute() {}, parentElement: null, querySelector: () => null });
  const counts = page.counts ? [el({})] : [];
  const pageEl = page.compare ? el(page.compare) : null;
  const doc = {
    querySelector: s => s === "[data-compare-page]" ? pageEl : null,
    querySelectorAll: s => s === "[data-compare-count]" ? counts : [],
    addEventListener() {},
  };
  vm.runInNewContext(src, { document: doc, window: {}, location: { replace: u => { replaced = u; } },
    localStorage: { getItem: k => store[k] ?? null, setItem: (k, v) => { store[k] = v; } }, JSON, encodeURIComponent });
  return { saved: JSON.parse(store["roleradar.compare"] ?? "[]"), replaced, count: counts[0] };
}
const check = (name, ok) => { console.log((ok ? "ok   " : "FAIL ") + name); if (!ok) process.exitCode = 1; };
let r = run({ compare: { compareAsked: "false", comparePage: "" } }, ["reed-1", "reed-2"]);
check("plain /compare keeps the picks", r.saved.join() === "reed-1,reed-2");
check("plain /compare opens them", r.replaced === "/compare?roles=reed-1%2Creed-2");
r = run({ compare: { compareAsked: "false", comparePage: "" } }, []);
check("plain /compare with no picks stays put", r.replaced === null && r.saved.length === 0);
r = run({ compare: { compareAsked: "true", comparePage: "reed-2" } }, ["reed-1", "reed-2"]);
check("Remove (roles=reed-2) saves what's shown", r.saved.join() === "reed-2" && r.replaced === null);
r = run({ compare: { compareAsked: "true", comparePage: "" } }, ["reed-1"]);
check("Remove the last (roles=) clears the picks", r.saved.length === 0 && r.replaced === null);
r = run({ counts: true }, ["reed-1", "reed-2"]);
check("role list shows Compare (2)", !r.count.hidden && r.count.textContent === "Compare (2)" && r.count.href === "/compare?roles=reed-1%2Creed-2");
r = run({ counts: true }, []);
check("nothing picked: no count link", r.count.hidden);
