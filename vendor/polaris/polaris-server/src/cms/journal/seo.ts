/**
 * RankMath-style on-page SEO analysis (pure, client-safe). Same 11 checks and scoring as Polaris:
 * score = passed / total × 100. Thresholds: ≥ 80 good, ≥ 50 fair, else poor.
 */

export interface SeoInput {
  title: string;
  metaDescription: string;
  slug: string;
  focusKeyword: string;
  content: string;
}

export interface SeoCheck {
  id: string;
  label: string;
  passed: boolean;
  hint: string;
}

export interface SeoResult {
  score: number;
  checks: SeoCheck[];
  wordCount: number;
  density: number;
}

const escapeRe = (s: string) => s.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");

export function analyzeSeo(input: SeoInput): SeoResult {
  const kw = input.focusKeyword.trim().toLowerCase();
  const title = input.title.toLowerCase();
  const meta = input.metaDescription.toLowerCase();
  const slug = input.slug.toLowerCase();
  const content = input.content;
  const lc = content.toLowerCase();

  const wordCount = content.trim().split(/\s+/).filter(Boolean).length;
  const kwCount = kw ? (lc.match(new RegExp(escapeRe(kw), "g")) ?? []).length : 0;
  const density = wordCount > 0 && kw ? (kwCount / wordCount) * 100 : 0;

  // First real paragraph: skip headings, images and blank blocks.
  const firstPara = (
    content.split(/\n\s*\n/).find((b) => b.trim() && !/^\s*(#|!\[)/.test(b)) ?? ""
  ).toLowerCase();
  const subheadings = (content.match(/^#{2,3}\s+.+$/gm) ?? []).map((h) => h.toLowerCase());
  // Root-relative links that aren't images.
  const internalLinks = (content.match(/(?<!!)\[[^\]]+\]\(\/[^)]+\)/g) ?? []).length;
  const images = content.match(/!\[[^\]]*\]\([^)]+\)/g) ?? [];
  const imagesWithAlt = images.filter((i) => /!\[[^\]]+\]/.test(i)).length;
  // Compare against the transliterated keyword: slugs are stored without diacritics
  // ("wizytówka google" → "wizytowka-google"), same rules as slugify() in config.ts.
  const kwSlug = kw
    .normalize("NFKD")
    .replace(/[\u0300-\u036f]/g, "")
    .replace(/ł/g, "l")
    .replace(/ø/g, "o")
    .replace(/æ/g, "ae")
    .replace(/œ/g, "oe")
    .replace(/ß/g, "ss")
    .replace(/&/g, " and ")
    .replace(/[^a-z0-9\s-]/g, " ")
    .trim()
    .replace(/[\s-]+/g, "-");

  const checks: SeoCheck[] = [
    { id: "kw-title", label: "Focus keyword in the SEO title", passed: !!kw && title.includes(kw), hint: "Add the focus keyword to the title." },
    { id: "kw-meta", label: "Focus keyword in the meta description", passed: !!kw && meta.includes(kw), hint: "Use the focus keyword in the meta description." },
    { id: "kw-slug", label: "Focus keyword in the URL slug", passed: !!kw && slug.includes(kwSlug), hint: "Include the focus keyword in the slug." },
    { id: "kw-first", label: "Focus keyword in the first paragraph", passed: !!kw && firstPara.includes(kw), hint: "Mention the focus keyword early, in the intro." },
    { id: "kw-subheading", label: "Focus keyword in a subheading (H2/H3)", passed: !!kw && subheadings.some((h) => h.includes(kw)), hint: "Add the focus keyword to at least one subheading." },
    { id: "density", label: "Keyword density 0.5% to 2.5%", passed: density >= 0.5 && density <= 2.5, hint: `Density is ${density.toFixed(2)}%. Aim for 0.5 to 2.5%.` },
    { id: "length", label: "At least 600 words", passed: wordCount >= 600, hint: `${wordCount} words so far.` },
    { id: "title-len", label: "SEO title 60 characters or fewer", passed: input.title.length > 0 && input.title.length <= 60, hint: `Title is ${input.title.length} characters.` },
    { id: "meta-len", label: "Meta description 50 to 160 characters", passed: input.metaDescription.length >= 50 && input.metaDescription.length <= 160, hint: `Meta description is ${input.metaDescription.length} characters.` },
    { id: "internal-link", label: "At least one internal link", passed: internalLinks >= 1, hint: "Link a project page, another post or a site page (Link Genius helps)." },
    { id: "image-alt", label: "At least one image with alt text", passed: imagesWithAlt >= 1, hint: "Add an image with descriptive alt text." },
  ];

  const score = Math.round((checks.filter((c) => c.passed).length / checks.length) * 100);
  return { score, checks, wordCount, density };
}

export type SeoGrade = "good" | "fair" | "poor";
export const seoGrade = (score: number): SeoGrade => (score >= 80 ? "good" : score >= 50 ? "fair" : "poor");
