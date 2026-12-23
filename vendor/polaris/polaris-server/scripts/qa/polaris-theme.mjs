// Reads this site's BRAND_COLOR and checks that every text and ground pair of the admin is readable, light and dark.
// node scripts/qa/polaris-theme.mjs [#hex]
import { readFileSync } from 'node:fs';
import { contrast, DEFAULT_BRAND, studioTokens } from '../../src/cms/studio/theme.ts';
const brand = process.argv[2] ?? readFileSync(new URL('../../src/cms/studio/shell-config.tsx', import.meta.url), 'utf8').match(/BRAND_COLOR\b[^#\n]*"(#[0-9a-f]{6})"/i)?.[1] ?? DEFAULT_BRAND;
const t = studioTokens(brand.toLowerCase()), n = t.neutral, bad = [];
const pair = (name, a, b) => { const c = contrast(a, b); if (c < 4.5) bad.push(`${name}: ${c.toFixed(2)}`); };
for (const i of [0, 1]) {
  const side = i ? 'dark' : 'light', a = t[side];
  for (const g of ['bg', 'bg-2', 'card', 'card-2']) for (const x of ['text', 'text-2', 'text-3']) pair(`${side} ${x} on ${g}`, n[x][i], n[g][i]);
  for (const g of [n.bg[i], n['bg-2'][i], n.card[i], a.soft]) pair(`${side} link`, a.text, g);
  pair(`${side} button`, a.on, a.fill);
  for (const x of ['side-text', 'side-quiet']) pair(`${side} ${x}`, n[x][i], n.side[i]);
}
console.log(bad.length ? `FAIL ${brand}\n${bad.join('\n')}` : `ok ${brand}: every pair is 4.5:1 or better`);
process.exit(bad.length ? 1 : 0);
