/**
 * ```chart blocks → an accessible SVG figure (pure, runs on the server and in the Studio preview).
 *
 *   ```chart
 *   type: bar            (bar, hbar or line)
 *   title: Organic clicks per week
 *   caption: Google Search Console, 1 Sep to 10 Nov 2026
 *   unit: clicks         (optional, appended to values in the data table)
 *   ---
 *   Week, Guides, News            ← optional header row: series names
 *   W36, 120, 80
 *   W37, 340, 95
 *   ```
 *
 * The SVG carries classes only (colours come from blog.css), no inline style, so it renders under
 * the site's style-src 'self' CSP. Every chart also ships its numbers as a table in <details>.
 */
import { labels, langLocale } from "./config";
import type { Element, ElementContent } from "hast";

export type ChartType = "bar" | "hbar" | "line";
export interface ChartSpec {
  type: ChartType;
  title: string;
  caption: string;
  unit: string;
  series: string[];
  rows: { label: string; values: (number | null)[] }[];
}

const META = new Set(["type", "title", "caption", "source", "unit"]);
/** A number cell. No thousands separators (spaces are ignored); "." or "," is the decimal mark, so
 *  "0,002" stays 0.002. Use ";" or tabs between columns when the data has decimal commas. */
const num = (s: string) => {
  const c = s.replace(/[\s\u00a0\u202f_]/g, "").replace(/%$/, "");
  if (!/^[+-]?\d+(?:[.,]\d+)?$/.test(c)) return null;
  return Number(c.replace(",", "."));
};
const splitRow = (line: string) => line.split(line.includes("\t") ? "\t" : line.includes(";") ? ";" : ",").map((c) => c.trim());

/** Parse the block; returns an error message instead of throwing so the page never breaks. */
export function parseChart(src: string): ChartSpec | { error: string } {
  const lines = src.split("\n").map((l) => l.trimEnd()).filter((l) => l.trim());
  const meta: Record<string, string> = {};
  let i = 0;
  for (; i < lines.length; i++) {
    const line = lines[i]!.trim();
    if (line === "---") {
      i++;
      break;
    }
    const m = /^([a-z]+)\s*:\s*(.*)$/i.exec(line);
    if (!m || !META.has(m[1]!.toLowerCase())) break;
    meta[m[1]!.toLowerCase()] = m[2]!.trim();
  }
  const data = lines.slice(i).map(splitRow).filter((r) => r.length >= 2);
  if (!data.length) return { error: "no data rows (label, value)" };
  let series: string[] = [];
  if (data[0]!.slice(1).some((c) => num(c) === null)) series = data.shift()!.slice(1);
  const width = Math.max(...data.map((r) => r.length - 1));
  if (!series.length) series = Array.from({ length: width }, (_, k) => (width === 1 ? meta["unit"] || "Value" : `Series ${k + 1}`));
  const rows = data.map((r) => ({ label: r[0]!, values: series.map((_, k) => num(r[k + 1] ?? "")) }));
  if (!rows.some((r) => r.values.some((v) => v !== null))) return { error: "no numeric values" };
  if (rows.length > 60) return { error: "too many rows (60 at most)" };
  const type = (["bar", "hbar", "line"] as const).find((t) => t === (meta["type"] ?? "bar").toLowerCase());
  if (!type) return { error: `unknown type "${meta["type"]}" (bar, hbar or line)` };
  return { type, title: meta["title"] ?? "", caption: meta["caption"] ?? meta["source"] ?? "", unit: meta["unit"] ?? "", series: series.slice(0, 4), rows: rows.map((r) => ({ ...r, values: r.values.slice(0, 4) })) };
}

/** 0 → max in 4–6 steps of 1/2/5 × 10^n. */
function ticks(min: number, max: number) {
  const span = max - min || Math.abs(max) || 1;
  const raw = span / 5;
  const mag = 10 ** Math.floor(Math.log10(raw));
  const step = [1, 2, 2.5, 5, 10].map((m) => m * mag).find((s) => span / s <= 6) ?? 10 * mag;
  const lo = Math.floor(min / step) * step;
  const hi = Math.ceil(max / step) * step;
  const out: number[] = [];
  for (let v = lo; v <= hi + step / 1e6; v += step) out.push(Math.round(v / step) * step);
  return out;
}

const el = (tagName: string, properties: Record<string, unknown>, children: ElementContent[] = []): Element => ({ type: "element", tagName, properties: properties as Element["properties"], children });
const txt = (value: string): ElementContent => ({ type: "text", value });
const r1 = (n: number) => Math.round(n * 10) / 10;

let chartCount = 0;

/** The figure: SVG + caption + data table. `lang` picks number formatting and labels. */
export function chartToHast(spec: ChartSpec, lang: string): Element {
  const id = `chart-${++chartCount}`;
  const fmt = new Intl.NumberFormat(langLocale(lang), { maximumFractionDigits: 2 });
  const f = (n: number) => fmt.format(n).replace(/\s/g, " ");
  const all = spec.rows.flatMap((r) => r.values.filter((v): v is number => v !== null));
  const t = ticks(Math.min(0, ...all), Math.max(0, ...all));
  const lo = t[0]!;
  const hi = t[t.length - 1]!;
  const n = spec.rows.length;
  const S = spec.series.length;
  const kids: ElementContent[] = [];
  const titleText = spec.title || (labels(lang).chart);
  kids.push(el("title", { id: `${id}-t` }, [txt(titleText)]));

  let W = 720;
  let H = 360;
  if (spec.type === "hbar") {
    // Horizontal bars: labels on the left, values on the bars' ends.
    const rowH = S > 1 ? 14 * S + 14 : 30;
    H = Math.max(140, n * rowH + 44);
    const left = Math.min(260, Math.max(90, Math.max(...spec.rows.map((r) => r.label.length)) * 7.4 + 16));
    const right = 70;
    const top = 8;
    const plotW = W - left - right;
    const x = (v: number) => left + ((v - lo) / (hi - lo || 1)) * plotW;
    for (const v of t) {
      kids.push(el("line", { className: ["chart__grid"], x1: r1(x(v)), x2: r1(x(v)), y1: top, y2: H - 28 }));
      kids.push(el("text", { className: ["chart__tick"], x: r1(x(v)), y: H - 10, textAnchor: "middle" }, [txt(f(v))]));
    }
    spec.rows.forEach((row, ri) => {
      const y0 = top + ri * rowH;
      kids.push(el("text", { className: ["chart__label"], x: left - 10, y: r1(y0 + rowH / 2 + 4), textAnchor: "end" }, [txt(row.label)]));
      row.values.forEach((v, si) => {
        if (v === null) return;
        const bh = S > 1 ? 12 : 18;
        const by = y0 + (rowH - bh * S - (S - 1) * 2) / 2 + si * (bh + 2);
        const a = x(Math.min(0, v));
        const b = x(Math.max(0, v));
        kids.push(el("rect", { className: ["chart__bar", `chart__s${si + 1}`], x: r1(a), y: r1(by), width: r1(Math.max(1, b - a)), height: bh, rx: 2 }));
        kids.push(el("text", { className: ["chart__value"], x: r1(b + 6), y: r1(by + bh / 2 + 4) }, [txt(f(v))]));
      });
    });
  } else {
    const left = 56;
    const right = 16;
    const top = 16;
    const bottom = 40;
    const plotW = W - left - right;
    const plotH = H - top - bottom;
    const y = (v: number) => top + plotH - ((v - lo) / (hi - lo || 1)) * plotH;
    for (const v of t) {
      kids.push(el("line", { className: [v === 0 ? "chart__zero" : "chart__grid"], x1: left, x2: W - right, y1: r1(y(v)), y2: r1(y(v)) }));
      kids.push(el("text", { className: ["chart__tick"], x: left - 8, y: r1(y(v) + 4), textAnchor: "end" }, [txt(f(v))]));
    }
    const slot = plotW / n;
    const every = Math.ceil(n / 12); // thin the x labels on long series
    spec.rows.forEach((row, ri) => {
      if (ri % every === 0) kids.push(el("text", { className: ["chart__label"], x: r1(left + slot * ri + slot / 2), y: H - 14, textAnchor: "middle" }, [txt(row.label)]));
    });
    if (spec.type === "bar") {
      const group = slot * 0.72;
      const bw = (group - (S - 1) * 3) / S;
      spec.rows.forEach((row, ri) =>
        row.values.forEach((v, si) => {
          if (v === null) return;
          const bx = left + slot * ri + (slot - group) / 2 + si * (bw + 3);
          const a = y(Math.max(0, v));
          const b = y(Math.min(0, v));
          kids.push(el("rect", { className: ["chart__bar", `chart__s${si + 1}`], x: r1(bx), y: r1(a), width: r1(bw), height: r1(Math.max(1, b - a)), rx: 2 }, [el("title", {}, [txt(`${row.label}: ${f(v)}${spec.unit ? ` ${spec.unit}` : ""}`)])]));
        }),
      );
    } else {
      spec.series.forEach((_, si) => {
        const pts = spec.rows.map((row, ri) => (row.values[si] == null ? null : [left + slot * ri + slot / 2, y(row.values[si]!)] as const));
        const d = pts.reduce((acc, p, k) => (p ? `${acc}${acc && pts[k - 1] ? "L" : "M"}${r1(p[0])} ${r1(p[1])}` : acc), "");
        kids.push(el("path", { className: ["chart__line", `chart__s${si + 1}`], d }));
        pts.forEach((p, ri) => {
          if (!p) return;
          kids.push(el("circle", { className: ["chart__dot", `chart__s${si + 1}`], cx: r1(p[0]), cy: r1(p[1]), r: n > 24 ? 2 : 3.5 }, [el("title", {}, [txt(`${spec.rows[ri]!.label}: ${f(spec.rows[ri]!.values[si]!)}${spec.unit ? ` ${spec.unit}` : ""}`)])]));
        });
      });
    }
  }

  const svg = el("svg", { className: ["chart__svg"], viewBox: `0 0 ${W} ${H}`, role: "img", ariaLabelledBy: `${id}-t`, focusable: "false" }, kids);
  const legend: ElementContent[] =
    S > 1 ? [el("ul", { className: ["chart__legend"], role: "list" }, spec.series.map((s, si) => el("li", { className: [`chart__key`, `chart__s${si + 1}`] }, [txt(s)])))] : [];
  const unit = spec.unit ? ` (${spec.unit})` : "";
  const table = el("details", { className: ["chart__data"] }, [
    el("summary", {}, [txt(labels(lang).chartData)]),
    el("div", { className: ["prose__table"], tabIndex: 0, role: "region", ariaLabel: labels(lang).chartData }, [
      el("table", {}, [
        el("thead", {}, [el("tr", {}, [el("th", {}, [txt("")]), ...spec.series.map((s) => el("th", { className: ["al-right"] }, [txt(s + unit)]))])]),
        el("tbody", {}, spec.rows.map((r) => el("tr", {}, [el("th", { scope: "row" }, [txt(r.label)]), ...r.values.map((v) => el("td", { className: ["al-right"] }, [txt(v === null ? "–" : f(v))]))]))),
      ]),
    ]),
  ]);
  const cap: ElementContent[] = [];
  if (spec.title) cap.push(el("span", { className: ["chart__title"] }, [txt(spec.title)]));
  if (spec.caption) cap.push(el("span", { className: ["chart__source"] }, [txt(spec.caption)]));
  return el("figure", { className: ["chart", `chart--${spec.type}`] }, [
    ...(cap.length ? [el("figcaption", {}, cap)] : []),
    ...legend,
    el("div", { className: ["chart__frame"] }, [svg]),
    table,
  ]);
}

/** Reset the id counter (one render = one page). */
export const resetChartIds = () => {
  chartCount = 0;
};
