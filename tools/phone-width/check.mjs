// Fails when a page is wider than a phone screen (round 4, PR 06): the role page was 683px wide on a 390px phone, so it
// could be dragged sideways and the tab bar slid off. Drives Chrome over its DevTools protocol with Node's own fetch and
// WebSocket, so it needs no packages. Usage: node tools/phone-width/check.mjs <base url> [width]
// CI runs it against the Docker image on demo data. Locally, point it at http://localhost:8080 or https://roleradar.uk.
import { spawn } from "node:child_process";
import { existsSync, mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";

const base = (process.argv[2] ?? "http://localhost:8080").replace(/\/$/, "");
const width = Number(process.argv[3] ?? 390);
const chrome = [process.env.CHROME, "/usr/bin/google-chrome", "/usr/bin/chromium", "C:/Program Files/Google/Chrome/Application/chrome.exe",
  "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"].filter(Boolean).find(existsSync);
if (!chrome) throw new Error("Chrome not found: set CHROME to its path");

const live = await (await fetch(`${base}/api/roles`)).json();
const ids = live.slice(0, 2).map(r => r.id);
if (ids.length < 2) throw new Error("Need two live roles to open a role page and Compare");
const pages = ["/", "/?category=all", `/roles/${ids[0]}`, `/compare?roles=${ids.join(",")}`, `/jobs/${live[0].category}`, "/jobs/in/london", `/jobs/${live[0].category}/in/london`, "/insights", "/advertisers", "/cv", "/check",
  "/applied", "/searches", "/profile", "/status", "/about", "/methodology", "/api-docs", "/privacy", "/terms", "/contact"];

const profile = mkdtempSync(join(tmpdir(), "roleradar-width-"));
// Port 0: Chrome picks a free port and writes it to DevToolsActivePort in the profile, so two runs never collide.
const browser = spawn(chrome, ["--headless=new", "--remote-debugging-port=0", `--user-data-dir=${profile}`, "--no-first-run", "--no-sandbox", "about:blank"], { stdio: "ignore" });
let failed = 0;
try {
  const target = await waitForTarget(profile);
  const ws = new WebSocket(target.webSocketDebuggerUrl);
  await new Promise((ok, fail) => { ws.onopen = ok; ws.onerror = fail; });
  let next = 0;
  const waiting = new Map();
  const events = [];
  ws.onmessage = m => { const msg = JSON.parse(m.data); if (msg.id && waiting.has(msg.id)) { waiting.get(msg.id)(msg); waiting.delete(msg.id); } else events.push(msg.method); };
  const send = (method, params = {}) => new Promise(ok => { const id = ++next; waiting.set(id, ok); ws.send(JSON.stringify({ id, method, params })); });
  await send("Page.enable");
  await send("Emulation.setDeviceMetricsOverride", { width, height: 844, deviceScaleFactor: 2, mobile: true });
  for (const path of pages) {
    events.length = 0;
    await send("Page.navigate", { url: base + path });
    for (let i = 0; i < 100 && !events.includes("Page.loadEventFired"); i++) await sleep(100);
    await sleep(500);   // Blazor and the page's own scripts settle
    const { result } = await send("Runtime.evaluate", { expression: "document.documentElement.scrollWidth", returnByValue: true });
    const wide = result.result.value;
    if (wide > width) { failed++; console.log(`FAIL ${wide}px ${path} (screen ${width}px)`); }
    else console.log(`ok   ${wide}px ${path}`);
  }
  ws.close();
} finally {
  browser.kill();
  await sleep(300);
  rmSync(profile, { recursive: true, force: true, maxRetries: 3 });
}
process.exit(failed ? 1 : 0);

async function waitForTarget(profile) {
  // Up to 30 seconds: a cold start on a busy CI runner has taken over 10.
  for (let i = 0; i < 300; i++) {
    try {
      const port = readFileSync(join(profile, "DevToolsActivePort"), "utf8").split("\n")[0].trim();
      const list = await (await fetch(`http://127.0.0.1:${port}/json/list`)).json(); const page = list.find(t => t.type === "page"); if (page) return page; }
    catch { /* not up yet */ }
    await sleep(100);
  }
  throw new Error("Chrome didn't start");
}

function sleep(ms) { return new Promise(r => setTimeout(r, ms)); }
