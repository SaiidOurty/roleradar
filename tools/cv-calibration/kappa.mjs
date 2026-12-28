// Compares Role Radar's CV grades with recruiters' grades of the same CVs (round 3, CV7).
//
//   node tools/cv-calibration/kappa.mjs grades.csv
//   node tools/cv-calibration/kappa.mjs --self-test
//
// grades.csv has a header and one row per grade: cv,part,grader,grade
//   cv      any id for the sample CV (never the CV itself)
//   part    overall, readable, market, evidence or uk
//   grader  "tool" for Role Radar's grade, or any name for a recruiter
//   grade   A to E
//
// For each part it prints Cohen's kappa between the tool and each recruiter, plain and with quadratic weights (which
// count a B-for-A disagreement as smaller than an E-for-A one), the mean across recruiters, and the same between pairs
// of recruiters, as the bar to aim for. Kappa: 1 is full agreement, 0 is what chance alone would give.
import { readFileSync } from "node:fs";

const LETTERS = ["A", "B", "C", "D", "E"];

export function kappa(pairs, weighted) {
  const k = LETTERS.length, n = pairs.length;
  if (n === 0) return NaN;
  const observed = Array.from({ length: k }, () => new Array(k).fill(0));
  for (const [a, b] of pairs) observed[LETTERS.indexOf(a)][LETTERS.indexOf(b)]++;
  const rows = observed.map(r => r.reduce((s, x) => s + x, 0));
  const cols = LETTERS.map((_, j) => observed.reduce((s, r) => s + r[j], 0));
  const w = (i, j) => (weighted ? ((i - j) * (i - j)) / ((k - 1) * (k - 1)) : i === j ? 0 : 1);
  let po = 0, pe = 0;
  for (let i = 0; i < k; i++)
    for (let j = 0; j < k; j++) {
      po += w(i, j) * observed[i][j] / n;
      pe += w(i, j) * (rows[i] * cols[j]) / (n * n);
    }
  return pe === 0 ? 1 : 1 - po / pe;
}

export function parse(csv) {
  const lines = csv.split(/\r?\n/).map(l => l.trim()).filter(Boolean);
  const head = lines.shift().toLowerCase().split(",").map(s => s.trim());
  const at = name => { const i = head.indexOf(name); if (i < 0) throw new Error(`The header needs a "${name}" column.`); return i; };
  const [cv, part, grader, grade] = ["cv", "part", "grader", "grade"].map(at);
  return lines.map((line, n) => {
    const cells = line.split(",").map(s => s.trim());
    const g = (cells[grade] ?? "").toUpperCase();
    if (!LETTERS.includes(g)) throw new Error(`Line ${n + 2}: grade "${cells[grade]}" isn't A to E.`);
    return { cv: cells[cv], part: cells[part].toLowerCase(), grader: cells[grader], grade: g };
  });
}

/** Grades two graders both gave, on the same CVs and part. */
function pairsOf(rows, part, a, b) {
  const of = who => new Map(rows.filter(r => r.part === part && r.grader === who).map(r => [r.cv, r.grade]));
  const ga = of(a), gb = of(b);
  return [...ga].filter(([cv]) => gb.has(cv)).map(([cv, g]) => [g, gb.get(cv)]);
}

export function report(rows) {
  const out = [];
  const fmt = x => (Number.isNaN(x) ? "  n/a" : x.toFixed(2).padStart(5));
  const mean = xs => { const v = xs.filter(x => !Number.isNaN(x)); return v.length ? v.reduce((s, x) => s + x, 0) / v.length : NaN; };
  for (const part of [...new Set(rows.map(r => r.part))]) {
    const recruiters = [...new Set(rows.filter(r => r.part === part && r.grader !== "tool").map(r => r.grader))];
    out.push(`\n${part}`);
    const tool = recruiters.map(r => {
      const p = pairsOf(rows, part, "tool", r);
      const [plain, weighted] = [kappa(p, false), kappa(p, true)];
      out.push(`  tool vs ${r.padEnd(14)} ${String(p.length).padStart(3)} CVs  kappa ${fmt(plain)}  weighted ${fmt(weighted)}`);
      return [plain, weighted];
    });
    out.push(`  tool vs recruiters (mean)          kappa ${fmt(mean(tool.map(t => t[0])))}  weighted ${fmt(mean(tool.map(t => t[1])))}`);
    const between = [];
    for (let i = 0; i < recruiters.length; i++)
      for (let j = i + 1; j < recruiters.length; j++) {
        const p = pairsOf(rows, part, recruiters[i], recruiters[j]);
        between.push([kappa(p, false), kappa(p, true)]);
      }
    if (between.length)
      out.push(`  recruiters with each other (mean)  kappa ${fmt(mean(between.map(t => t[0])))}  weighted ${fmt(mean(between.map(t => t[1])))}`);
  }
  return out.join("\n");
}

function selfTest() {
  const near = (a, b) => Math.abs(a - b) < 1e-9;
  const check = (ok, what) => { if (!ok) { console.error(`FAILED: ${what}`); process.exit(1); } };
  check(near(kappa([["A", "A"], ["B", "B"], ["C", "C"]], false), 1), "full agreement is 1");
  // Worked example: 50 pairs, 20 A/A, 5 A/B, 10 B/A, 15 B/B. po = 0.7, pe = 0.5 * 0.6 + 0.5 * 0.4 = 0.5, kappa = 0.4.
  const pairs = [...Array(20).fill(["A", "A"]), ...Array(5).fill(["A", "B"]), ...Array(10).fill(["B", "A"]), ...Array(15).fill(["B", "B"])];
  check(near(kappa(pairs, false), 0.4), "the worked example gives 0.4");
  check(kappa([["A", "B"], ["A", "B"], ["E", "A"]], true) < kappa([["A", "B"], ["A", "B"], ["E", "E"]], true), "weighted kappa punishes far disagreements more");
  const rows = parse("cv,part,grader,grade\n1,overall,tool,A\n1,overall,sam,A\n2,overall,tool,C\n2,overall,sam,c\n");
  check(near(kappa(pairsOf(rows, "overall", "tool", "sam"), false), 1), "parsing pairs grades by CV");
  let threw = false; try { parse("cv,part,grader,grade\n1,overall,tool,F\n"); } catch { threw = true; }
  check(threw, "a grade outside A to E is refused");
  console.log("self-test passed");
}

if (process.argv[2] === "--self-test") selfTest();
else if (process.argv[2]) console.log(report(parse(readFileSync(process.argv[2], "utf8"))));
else if (import.meta.url === `file://${process.argv[1]}` || process.argv[1]?.endsWith("kappa.mjs")) {
  console.error("Usage: node tools/cv-calibration/kappa.mjs grades.csv   (or --self-test)");
  process.exit(2);
}
