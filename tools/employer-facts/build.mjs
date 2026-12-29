// Builds Role Radar's two employer-facts files (round 4, PR 19) from the official downloads:
//   node tools/employer-facts/build.mjs <gender-pay-gap.csv> <year> <disability-confident.xlsx> <list-month YYYY-MM>
// Gender pay gap: https://gender-pay-gap.service.gov.uk/viewing/download (the year's CSV, e.g. /viewing/download-data/2025).
// Disability Confident: https://www.gov.uk/government/publications/disability-confident-employers-that-have-signed-up (.xlsx).
// Both are under the Open Government Licence v3.0. Only what Role Radar shows is kept: no addresses, postcodes or the
// named person responsible for a pay gap report.
import { readFileSync, writeFileSync } from "fs";
import { sheets } from "./xlsx.mjs";

const [gpgPath, year, dcPath, listMonth] = process.argv.slice(2);
if (!gpgPath || !/^\d{4}$/.test(year ?? "") || !dcPath || !/^\d{4}-\d{2}$/.test(listMonth ?? "")) {
  console.error("usage: build.mjs <gender-pay-gap.csv> <year> <disability-confident.xlsx> <YYYY-MM>");
  process.exit(1);
}
const out = new URL("../../src/RoleRadar.Infrastructure/Employers/Data/", import.meta.url);

function parseCsv(text) {
  const rows = []; let row = [], field = "", quoted = false;
  for (let i = 0; i < text.length; i++) {
    const c = text[i];
    if (quoted) { if (c === '"') { if (text[i + 1] === '"') { field += '"'; i++; } else quoted = false; } else field += c; }
    else if (c === '"') quoted = true;
    else if (c === ",") { row.push(field); field = ""; }
    else if (c === "\n") { row.push(field.replace(/\r$/, "")); rows.push(row); row = []; field = ""; }
    else field += c;
  }
  if (field || row.length) { row.push(field); rows.push(row); }
  return rows;
}
const cell = v => /[",\n]/.test(v) ? `"${v.replaceAll('"', '""')}"` : v;
const line = values => values.map(v => cell(String(v ?? "").replace(/\s+/g, " ").trim())).join(",");

// Gender pay gap: one row per company number (private and voluntary sectors have one; public bodies don't).
const [head, ...rows] = parseCsv(readFileSync(gpgPath, "utf8"));
const at = name => { const i = head.indexOf(name); if (i < 0) throw new Error(`no ${name} column`); return i; };
const gpg = new Map();
for (const r of rows) {
  const number = (r[at("CompanyNumber")] ?? "").trim().toUpperCase();
  if (!/^[A-Z0-9]{8}$/.test(number) || gpg.has(number)) continue;
  gpg.set(number, [number, r[at("EmployerId")], r[at("EmployerName")], r[at("EmployerSize")], r[at("DiffMedianHourlyPercent")], r[at("DiffMeanHourlyPercent")]]);
}
const yearTo = Number(year) + 1;
writeFileSync(new URL(`gender-pay-gap.csv`, out), [
  `# Gender pay gap reports for the snapshot date 5 April ${year} (reporting year ${year} to ${yearTo}), one row per company number.`,
  `# Source: https://gender-pay-gap.service.gov.uk/viewing/download-data/${year}, downloaded ${new Date().toISOString().slice(0, 10)}.`,
  "# Contains public sector information licensed under the Open Government Licence v3.0.",
  "# Rebuild with tools/employer-facts/build.mjs. Only these columns are kept; the gaps are percentages (positive: men paid more).",
  `# year,${year}`,
  "company_number,employer_id,name,size,median_hourly_gap,mean_hourly_gap",
  ...[...gpg.values()].sort((a, b) => a[0].localeCompare(b[0])).map(line),
].join("\n") + "\n");

// Disability Confident: the business name and level, as listed.
const sheet = Object.values(sheets(dcPath))[0];
const h = sheet[0].map(x => x.toLowerCase());
const nameAt = h.findIndex(x => x.startsWith("business_name")), levelAt = h.findIndex(x => x.startsWith("dc_level")), sectorAt = h.indexOf("sector");
if (nameAt < 0 || levelAt < 0 || sectorAt < 0) throw new Error("Disability Confident columns not found: " + sheet[0].join(","));
// Recruitment agencies are left out: an agency's own sign-up says nothing about the employers it recruits for.
const valid = sheet.slice(1).filter(r => r[nameAt]?.trim() && /^(committed|employer|leader)$/i.test(r[levelAt]?.trim() ?? ""));
const dc = valid.filter(r => !/recruitment/i.test(r[sectorAt] ?? "")).map(r => [r[nameAt], r[levelAt]]);
console.log(`Disability Confident: ${sheet.length - 1} rows, ${sheet.length - 1 - valid.length} without a level, ${valid.length - dc.length} recruitment agencies left out`);
writeFileSync(new URL(`disability-confident.csv`, out), [
  `# Employers signed up to the Disability Confident scheme, as listed in ${listMonth} (name and level only; recruitment agencies left out).`,
  "# Source: https://www.gov.uk/government/publications/disability-confident-employers-that-have-signed-up (the .xlsx),",
  `# downloaded ${new Date().toISOString().slice(0, 10)}. Contains public sector information licensed under the Open Government Licence v3.0.`,
  "# Rebuild with tools/employer-facts/build.mjs.",
  `# listed,${listMonth}`,
  "name,level",
  ...dc.map(([n, l]) => line([n, l[0].toUpperCase() + l.slice(1).toLowerCase()])),
].join("\n") + "\n");
console.log(`gender pay gap: ${gpg.size} companies; Disability Confident: ${dc.length} employers`);
