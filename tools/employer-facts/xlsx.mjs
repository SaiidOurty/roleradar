// A minimal .xlsx reader for the Disability Confident list: the zip's shared strings and one sheet, cells as text.
// No dependencies: a .xlsx is a zip of XML files, and every entry here is stored or deflated.
import { readFileSync } from "fs";
import { inflateRawSync } from "zlib";

export function entries(path) {
  const buf = readFileSync(path);
  const end = buf.lastIndexOf(Buffer.from([0x50, 0x4b, 0x05, 0x06]));
  const count = buf.readUInt16LE(end + 10);
  let at = buf.readUInt32LE(end + 16);
  const files = {};
  for (let i = 0; i < count; i++) {
    const method = buf.readUInt16LE(at + 10), size = buf.readUInt32LE(at + 20);
    const nameLen = buf.readUInt16LE(at + 28), extraLen = buf.readUInt16LE(at + 30), commentLen = buf.readUInt16LE(at + 32);
    const local = buf.readUInt32LE(at + 42);
    const name = buf.toString("utf8", at + 46, at + 46 + nameLen);
    const dataAt = local + 30 + buf.readUInt16LE(local + 26) + buf.readUInt16LE(local + 28);
    const raw = buf.subarray(dataAt, dataAt + size);
    files[name] = () => (method === 0 ? raw : inflateRawSync(raw)).toString("utf8");
    at += 46 + nameLen + extraLen + commentLen;
  }
  return files;
}

const decode = s => s.replace(/&lt;/g, "<").replace(/&gt;/g, ">").replace(/&quot;/g, '"').replace(/&apos;/g, "'").replace(/&amp;/g, "&");

/** Every sheet's rows as arrays of text, keyed by sheet name. */
export function sheets(path) {
  const files = entries(path);
  const shared = files["xl/sharedStrings.xml"]
    ? [...files["xl/sharedStrings.xml"]().matchAll(/<si>([\s\S]*?)<\/si>/g)].map(m => decode([...m[1].matchAll(/<t[^>]*>([\s\S]*?)<\/t>/g)].map(t => t[1]).join("")))
    : [];
  const book = files["xl/workbook.xml"]();
  const rels = files["xl/_rels/workbook.xml.rels"]();
  const out = {};
  for (const [, name, rid] of book.matchAll(/<sheet [^>]*name="([^"]+)"[^>]*r:id="([^"]+)"/g)) {
    const target = rels.match(new RegExp(`Id="${rid}"[^>]*Target="([^"]+)"`))?.[1] ?? rels.match(new RegExp(`Target="([^"]+)"[^>]*Id="${rid}"`))[1];
    const xml = files["xl/" + target.replace(/^\/?xl\//, "")]();
    out[decode(name)] = [...xml.matchAll(/<row[^>]*>([\s\S]*?)<\/row>/g)].map(r => {
      const row = [];
      for (const c of r[1].matchAll(/<c r="([A-Z]+)\d+"([^>]*?)(?:\/>|>([\s\S]*?)<\/c>)/g)) {
        const col = [...c[1]].reduce((n, ch) => n * 26 + ch.charCodeAt(0) - 64, 0) - 1;
        const v = c[3]?.match(/<v>([\s\S]*?)<\/v>/)?.[1] ?? c[3]?.match(/<t[^>]*>([\s\S]*?)<\/t>/)?.[1];
        row[col] = v === undefined ? "" : /t="s"/.test(c[2]) ? shared[+v] : decode(v);
      }
      return Array.from(row, x => x ?? "");
    });
  }
  return out;
}
