// Renders a share card (og:image, 1200 x 630) per main page from card.html, swapping its headline and line, into
// wwwroot/og/{name}.png. SitePages points each page at its card. Run from the repo root: node tools/og-image/render-pages.mjs
import { execFileSync } from "node:child_process";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join, resolve } from "node:path";

// Keep headlines short (about 30 characters): the card has room for two lines at this size.
export const cards = {
  insights: ["Counted per role, <span>not per advert.</span>", "Skills in demand, what each skill adds to pay, and salaries by region and level."],
  advertisers: ["Recruiter <span>report cards.</span>", "How often each advertiser re-posts a job as new, and how many agencies chase one role."],
  check: ["Is this advert <span>a scam?</span>", "Paste a UK job advert to check it for scam signs and find the same role elsewhere."],
  about: ["How Role Radar <span>works.</span>", "Where the adverts come from, how duplicates merge and how each role is scored."],
  "api-docs": ["Free jobs API <span>and RSS.</span>", "Read-only JSON and feeds for UK tech roles and market numbers. No key needed."],
  blog: ["Job market <span>articles.</span>", "Ghost jobs, reposts, hidden pay, contract rates and visa sponsors, from our data."],
};

const here = dirname(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, "$1"));
const template = readFileSync(join(here, "card.html"), "utf8");
const out = resolve("src/RoleRadar.Web/wwwroot/og");
const chrome = ["C:/Program Files/Google/Chrome/Application/chrome.exe", "C:/Program Files (x86)/Google/Chrome/Application/chrome.exe",
  "/usr/bin/google-chrome", "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"].find(existsSync);
if (!chrome) throw new Error("Chrome not found");
mkdirSync(out, { recursive: true });
const work = mkdtempSync(join(tmpdir(), "roleradar-og-"));

for (const [name, [headline, line]] of Object.entries(cards)) {
  const html = template
    .replace(/<h1>[\s\S]*?<\/h1>/, `<h1>${headline}</h1>`)
    .replace(/<p>[\s\S]*?<\/p>/, `<p>${line}</p>`);
  const page = join(here, `.card-${name}.html`);            // beside card.html, so its relative font path resolves
  writeFileSync(page, html);
  execFileSync(chrome, ["--headless=new", "--disable-gpu", "--hide-scrollbars", `--user-data-dir=${join(work, "profile")}`,
    "--window-size=1200,630", `--screenshot=${join(out, `${name}.png`)}`, page], { stdio: "ignore" });
  (await import("node:fs")).rmSync(page);
}
console.log("cards written to", out);
