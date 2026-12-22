// Renders the site icons from wwwroot/icon.svg (Ping's face, PingArt.FaceSvg) with headless Chrome:
// favicon.ico (16 + 32, transparent), apple-touch-icon.png (180) and icon-192.png / icon-512.png for the manifest
// (on the brand's lagoon tint, as phones show icons on a square). Run from the repo root: node tools/icons/render-icons.mjs
import { execFileSync } from "node:child_process";
import { existsSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";

const root = resolve("src/RoleRadar.Web/wwwroot");
const svg = readFileSync(join(root, "icon.svg"), "utf8");
const chrome = ["C:/Program Files/Google/Chrome/Application/chrome.exe", "C:/Program Files (x86)/Google/Chrome/Application/chrome.exe",
  "/usr/bin/google-chrome", "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"].find(existsSync);
if (!chrome) throw new Error("Chrome not found");
const work = mkdtempSync(join(tmpdir(), "roleradar-icons-"));

function render(size, tinted) {
  const pad = tinted ? Math.round(size * 0.1) : 0;
  const html = `<!DOCTYPE html><html><head><style>*{margin:0}html,body{width:${size}px;height:${size}px;overflow:hidden;` +
    `background:${tinted ? "#dbf2f4" : "transparent"}}svg{display:block;width:${size - 2 * pad}px;height:${size - 2 * pad}px;margin:${pad}px}</style>` +
    `</head><body>${svg}</body></html>`;
  const page = join(work, `icon-${size}-${tinted}.html`), out = join(work, `icon-${size}-${tinted}.png`);
  writeFileSync(page, html);
  execFileSync(chrome, ["--headless=new", "--disable-gpu", "--hide-scrollbars", "--default-background-color=00000000",
    `--user-data-dir=${join(work, "profile")}`, `--window-size=${size},${size}`, `--screenshot=${out}`, page], { stdio: "ignore" });
  return readFileSync(out);
}

/** An .ico holding PNG images (supported by every current browser). */
function ico(pngs) {
  const header = Buffer.alloc(6 + 16 * pngs.length);
  header.writeUInt16LE(0, 0); header.writeUInt16LE(1, 2); header.writeUInt16LE(pngs.length, 4);
  let offset = header.length;
  pngs.forEach(({ size, data }, i) => {
    const e = 6 + 16 * i;
    header.writeUInt8(size >= 256 ? 0 : size, e); header.writeUInt8(size >= 256 ? 0 : size, e + 1);
    header.writeUInt16LE(1, e + 4); header.writeUInt16LE(32, e + 6);
    header.writeUInt32LE(data.length, e + 8); header.writeUInt32LE(offset, e + 12);
    offset += data.length;
  });
  return Buffer.concat([header, ...pngs.map(p => p.data)]);
}

writeFileSync(join(root, "favicon.ico"), ico([16, 32].map(size => ({ size, data: render(size, false) }))));
writeFileSync(join(root, "apple-touch-icon.png"), render(180, true));
writeFileSync(join(root, "icon-192.png"), render(192, true));
writeFileSync(join(root, "icon-512.png"), render(512, true));
console.log("icons written to", root);
