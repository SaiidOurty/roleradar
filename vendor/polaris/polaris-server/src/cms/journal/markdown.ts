/**
 * Article body renderer (pure; the public post page on the server and the Studio preview in the
 * browser run the same code, so the preview is exact).
 *
 * Markdown (GFM: tables, footnotes, task lists, strikethrough) → HTML string. Raw HTML in the source
 * is dropped (agent-written content is safe), and the output never contains a `style` attribute or
 * inline script, so it renders under the strict CSP (style-src 'self', script-src 'self'):
 * - table alignment becomes al-left / al-center / al-right classes;
 * - code fences get highlight.js classes (lowlight), coloured by blog.css;
 * - ```chart fences become SVG charts (./chart.ts);
 * - an image alone in a paragraph becomes <figure>, its Markdown title becomes the <figcaption>:
 *   ![Alt text](/media/<id>/x.webp "Caption shown under the figure");
 * - H2/H3 get stable ids (and a # anchor) for the table of contents; a stray H1 is demoted to H2.
 */
import { unified } from "unified";
import remarkParse from "remark-parse";
import remarkGfm from "remark-gfm";
import remarkRehype from "remark-rehype";
import rehypeStringify from "rehype-stringify";
import { createLowlight, common } from "lowlight";
import { toString } from "hast-util-to-string";
import { visit, SKIP } from "unist-util-visit";
import type { Element, ElementContent, Root as HastRoot, RootContent } from "hast";
import type { Code, Root as MdRoot } from "mdast";
import { DEFAULT_LANG, labels, slugify } from "./config";
import { chartToHast, parseChart, resetChartIds } from "./chart";

export interface Heading {
  id: string;
  text: string;
  level: 2 | 3;
}

/** Pixel sizes of uploaded images (/media/<id>/…), keyed by id; see getMediaSizes. */
export type ImageSizes = Record<string, { width: number; height: number }>;

export interface RenderOptions {
  lang?: string;
  sizes?: ImageSizes;
  /** Address of the page, put before "#part" links: needed on sites with <base href="/"> (Blazor). */
  base?: string;
}

const RESERVED_IDS = ["main", "menu", "toc", "post-title", "post-body", "related", "footnote-label"];
const lowlight = createLowlight(common);
const LANG_ALIAS: Record<string, string> = { sh: "bash", shell: "bash", zsh: "bash", console: "bash", ts: "typescript", js: "javascript", yml: "yaml", html: "xml", astro: "xml", dockerfile: "dockerfile", conf: "nginx" };
const mediaId = (src: string) => src.match(/\/media\/([0-9a-f-]{36})\//i)?.[1]?.toLowerCase();
const isInternal = (href: string) => href.startsWith("/") || href.startsWith("#");
const el = (tagName: string, properties: Element["properties"], children: ElementContent[] = []): Element => ({ type: "element", tagName, properties, children });
const classes = (n: Element) => (Array.isArray(n.properties["className"]) ? (n.properties["className"] as string[]) : []);

/** remark: ```chart fences → hast figures (mdast-util-to-hast honours data.hName / hChildren). */
function remarkCharts(lang: string) {
  return (tree: MdRoot) => {
    visit(tree, "code", (node: Code, index, parent) => {
      if (node.lang !== "chart" || !parent || index == null) return;
      const spec = parseChart(node.value);
      if ("error" in spec) {
        node.lang = "text";
        node.meta = null;
        node.value = `${labels(lang).chartError} (${spec.error})\n\n${node.value}`;
        return;
      }
      const fig = chartToHast(spec, lang);
      parent.children[index] = { type: "paragraph", children: [], data: { hName: fig.tagName, hProperties: fig.properties as Record<string, string>, hChildren: fig.children } } as never;
      return SKIP;
    });
  };
}

/** rehype: headings, links, figures, tables, code highlighting. Collects the outline into `out`. */
function rehypePolaris(opts: Required<RenderOptions>, out: Heading[]) {
  return (tree: HastRoot) => {
    // Ids the page itself uses: a heading called "Main" must not become a second #main.
    const seen = new Map<string, number>(RESERVED_IDS.map((r) => [r, 1]));
    const unique = (base: string) => {
      const n = seen.get(base) ?? 0;
      seen.set(base, n + 1);
      return n ? `${base}-${n + 1}` : base;
    };
    visit(tree, "element", (node: Element, index, parent) => {
      // Footnotes section: keep remark-rehype's own ids and its sr-only heading.
      if (node.tagName === "section" && node.properties["dataFootnotes"] !== undefined) return SKIP;

      if (node.tagName === "h1" || node.tagName === "h2" || node.tagName === "h3") {
        if (node.tagName === "h1") node.tagName = "h2";
        const text = toString(node).trim();
        const id = unique(slugify(text) || "section");
        node.properties["id"] = id;
        out.push({ id, text, level: node.tagName === "h3" ? 3 : 2 });
        node.children.push(el("a", { href: `#${id}`, className: ["prose__anchor"], ariaLabel: `${labels(opts.lang).linkToSection}: ${text}` }, [{ type: "text", value: "#" }]));
        return SKIP;
      }

      if (node.tagName === "a") {
        const href = String(node.properties["href"] ?? "");
        if (href && !isInternal(href) && !href.startsWith("mailto:")) {
          const title = String(node.properties["title"] ?? "");
          const rel = ["noopener", "noreferrer"];
          if (/sponsored/i.test(title)) rel.push("sponsored", "nofollow");
          else if (/nofollow/i.test(title)) rel.push("nofollow");
          if (/^(nofollow|sponsored)$/i.test(title.trim())) delete node.properties["title"];
          node.properties["rel"] = rel;
          node.properties["target"] = "_blank";
        }
        return;
      }

      if (node.tagName === "img") {
        const src = String(node.properties["src"] ?? "");
        const id = mediaId(src);
        const size = id ? opts.sizes[id] : undefined;
        if (size) {
          node.properties["width"] = size.width;
          node.properties["height"] = size.height;
        }
        node.properties["loading"] = "lazy";
        node.properties["decoding"] = "async";
        node.properties["alt"] ??= "";
        return;
      }

      // An image alone in a paragraph → figure (+ caption from the Markdown title).
      if (node.tagName === "p" && parent && index != null) {
        const kids = node.children.filter((c) => !(c.type === "text" && !c.value.trim()));
        const only = kids.length === 1 ? kids[0] : undefined;
        const img = only?.type === "element" && only.tagName === "img" ? only : only?.type === "element" && only.tagName === "a" && only.children.length === 1 && only.children[0]?.type === "element" && only.children[0].tagName === "img" ? (only.children[0] as Element) : null;
        if (img && only?.type === "element") {
          const caption = String(img.properties["title"] ?? "").trim();
          delete img.properties["title"];
          const fig = el("figure", { className: ["prose__fig"] }, [only, ...(caption ? [el("figcaption", {}, [{ type: "text", value: caption }])] : [])]);
          (parent.children as RootContent[])[index] = fig;
          return; // visit the figure's children (the img) next
        }
        return;
      }

      if (node.tagName === "table" && parent && index != null && !(parent.type === "element" && classes(parent).includes("prose__table"))) {
        (parent.children as RootContent[])[index] = el("div", { className: ["prose__table"], tabIndex: 0, role: "region", ariaLabel: labels(opts.lang).table }, [node]);
        return;
      }

      if ((node.tagName === "td" || node.tagName === "th") && node.properties["align"]) {
        node.properties["className"] = [...classes(node), `al-${String(node.properties["align"])}`];
        delete node.properties["align"];
        return;
      }

      if (node.tagName === "pre") {
        const code = node.children.find((c): c is Element => c.type === "element" && c.tagName === "code");
        if (!code) return;
        const langClass = classes(code).find((c) => c.startsWith("language-"));
        const raw = langClass?.slice(9).toLowerCase() ?? "";
        const name = LANG_ALIAS[raw] ?? raw;
        node.properties["className"] = ["prose__code"];
        if (raw && raw !== "text" && raw !== "plain") node.properties["dataLang"] = raw;
        if (name && lowlight.registered(name)) {
          try {
            const res = lowlight.highlight(name, toString(code));
            code.children = res.children as ElementContent[];
            code.properties["className"] = ["hljs", `language-${name}`];
          } catch {
            /* leave it plain */
          }
        }
        return SKIP;
      }
      return;
    });
  };
}

/** Markdown → { html, headings }. */
export function renderMarkdown(md: string, options: RenderOptions = {}) {
  const opts: Required<RenderOptions> = { lang: options.lang ?? DEFAULT_LANG, sizes: options.sizes ?? {}, base: options.base ?? "" };
  const headings: Heading[] = [];
  resetChartIds();
  const file = unified()
    .use(remarkParse)
    .use(remarkGfm)
    .use(() => remarkCharts(opts.lang))
    .use(remarkRehype, {
      allowDangerousHtml: false,
      footnoteLabel: labels(opts.lang).footnotes,
      footnoteBackLabel: labels(opts.lang).backToContent,
    })
    .use(() => rehypePolaris(opts, headings))
    .use(() => (tree: HastRoot) => {
      if (opts.base) visit(tree, "element", (n: Element) => {
        const href = n.properties["href"];
        if (n.tagName === "a" && typeof href === "string" && href.startsWith("#")) n.properties["href"] = opts.base + href;
      });
    })
    .use(rehypeStringify)
    .processSync(md);
  return { html: String(file), headings };
}
