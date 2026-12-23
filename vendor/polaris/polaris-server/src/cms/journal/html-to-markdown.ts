/**
 * WordPress post HTML (blocks, classic editor and shortcodes) → the Markdown Polaris stores. Pure.
 * What Markdown cannot hold becomes the closest honest thing (a video becomes a link to it) or is left
 * out and named in `notes`, so nothing disappears without a word.
 */
import { unified } from "unified";
import rehypeParse from "rehype-parse";
import rehypeRemark from "rehype-remark";
import remarkGfm from "remark-gfm";
import remarkStringify from "remark-stringify";
import { toString } from "hast-util-to-string";
import { SKIP, visit } from "unist-util-visit";
import type { Element, ElementContent, Root, RootContent } from "hast";
import { slugify } from "./config";
import { safeDecode } from "./wxr";

export interface ConvertOptions {
  /** New address of a link, or null to keep the text without the link. */
  link?: (href: string) => string | null;
  /** New address of a picture. Called once for every picture in the text. */
  image?: (src: string, alt: string) => string;
  /** Library pictures by id: galleries and missing alt texts. */
  images?: Record<string, { url: string; alt: string; caption: string }>;
  /** Picture ids of a [gallery] without ids. */
  gallery?: number[];
  /** The "footnotes" field of the block editor: JSON [{ id, content }]. */
  footnotes?: string;
}

const el = (tagName: string, properties: Element["properties"], children: ElementContent[] = []): Element => ({ type: "element", tagName, properties, children });
const txt = (value: string): ElementContent => ({ type: "text", value });
const esc = (s: string) => s.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/"/g, "&quot;");
const isEl = (n: unknown, ...names: string[]): n is Element => (n as Element)?.type === "element" && (!names.length || names.includes((n as Element).tagName));
const blank = (n: { type: string; value?: string }) => n.type === "comment" || (n.type === "text" && !n.value!.trim());
const str = (v: unknown) => (typeof v === "string" ? v : "");
const classes = (n: Element) => (Array.isArray(n.properties["className"]) ? (n.properties["className"] as unknown[]).map(String) : []);

/* ── Text stage: shortcodes and the classic editor's line breaks ───── */

/** Blocks whose output WordPress makes on the fly but whose loss changes nothing in the text. */
const QUIET_BLOCKS = /^(more|nextpage|spacer|separator|footnotes|template-part)$/;

function shortcodes(html: string, opts: ConvertOptions, lost: Set<string>) {
  const get = (attrs: string, name: string) => new RegExp(`(?:^|\\s)${name}=(?:"([^"]*)"|'([^']*)'|([^\\s\\]]+))`, "i").exec(attrs)?.slice(1).find(Boolean) ?? "";
  const figure = (img: string, caption: string) => `\n\n<figure>${img}${caption ? `<figcaption>${caption}</figcaption>` : ""}</figure>\n\n`;
  const media = (attrs: string, label: string) => {
    const src = ["src", "url", "mp4", "webm", "m4v", "mp3", "m4a", "ogg", "wav"].map((k) => get(attrs, k)).find(Boolean);
    return src ? `\n\n<p><a href="${src}">${label}</a></p>\n\n` : "";
  };
  let out = html
    .replace(/\[(wp_)?caption([^\]]*)\]([\s\S]*?)\[\/(?:wp_)?caption\]/gi, (_all, _wp, attrs: string, inner: string) => {
      const m = /^\s*((?:<a\b[^>]*>\s*)?<img\b[^>]*>(?:\s*<\/a>)?)([\s\S]*)$/i.exec(inner);
      return m ? figure(m[1]!, (m[2]!.trim() || get(attrs, "caption")).replace(/\n+/g, " ")) : inner;
    })
    .replace(/\[gallery([^\]]*)\]/gi, (_all, attrs: string) => {
      const ids = get(attrs, "ids") ? get(attrs, "ids").split(",").map((x) => x.trim()) : (opts.gallery ?? []).map(String);
      const found = ids.map((id) => opts.images?.[id]).filter((x) => x !== undefined);
      if (found.length < ids.length || !ids.length) lost.add("");
      return found.map((x) => figure(`<img src="${esc(x.url)}" alt="${esc(x.alt)}">`, esc(x.caption))).join("");
    })
    .replace(/\[embed[^\]]*\]\s*([^\s[]+)\s*\[\/embed\]/gi, "\n\n<p>$1</p>\n\n")
    .replace(/\[(video|audio)([^\]]*)\](?:\s*\[\/\1\])?/gi, (_all, kind: string, attrs: string) => media(attrs, kind.toLowerCase() === "video" ? "Watch the video" : "Listen to the recording"))
    .replace(/\[youtube[^\]]*?(https?:\/\/[^\s\]"']+)[^\]]*\]/gi, "\n\n<p>$1</p>\n\n");
  // Anything else that is clearly a shortcode: keep the text it wraps, drop the tag. "[1]" and "[sic]" stay.
  const paired = new Set([...out.matchAll(/\[\/([a-z][\w-]*)\]/gi)].map((m) => m[1]!.toLowerCase()));
  out = out.replace(/(?<!\[)\[(\/?)([a-z][\w-]*)((?:\s[^\]]*)?)\](?!\])/gi, (all, _slash, name: string, attrs: string) => {
    if (!paired.has(name.toLowerCase()) && !/\s[\w-]+=/.test(attrs) && !/\/$/.test(attrs) && !name.includes("_")) return all;
    lost.add(name.toLowerCase());
    return "";
  });
  return out.replace(/\[\[([^\]]*)\]\]/g, "[$1]");
}

const BLOCK = "(?:table|thead|tbody|tfoot|tr|td|th|caption|colgroup|col|div|dl|dt|dd|ul|ol|li|pre|form|blockquote|address|p|h[1-6]|hr|section|article|aside|header|footer|figure|figcaption|details|summary|nav|main|center)";
const OPEN = new RegExp(`(<${BLOCK}(?=[\\s/>])[^>]*>)`, "gi");
const CLOSE = new RegExp(`(</${BLOCK}\\s*>)`, "gi");
const STARTS = new RegExp(`^</?${BLOCK}(?=[\\s/>])[^>]*>`, "i");

/** The classic editor saves paragraphs as empty lines and breaks as line ends (WordPress: wpautop). */
export function autop(html: string) {
  return html
    .replace(/<[^>]*>/g, (tag) => tag.replace(/\n/g, " "))
    .replace(OPEN, "\n\n$1")
    .replace(CLOSE, "$1\n\n")
    .split(/\n\s*\n/)
    .map((part) => part.trim())
    .filter(Boolean)
    .map((part) => {
      const lines = (s: string) => s.replace(/(<br\s*\/?>)?[ \t]*\n/gi, "<br>");
      const tag = STARTS.exec(part)?.[0];
      return tag ? tag + lines(part.slice(tag.length).trim()) : `<p>${lines(part)}</p>`;
    })
    .join("\n");
}

function toHtml(content: string, opts: ConvertOptions, lost: Set<string>, notes: Set<string>) {
  // Code is set aside first: nothing in it is a shortcode or a paragraph.
  const kept: string[] = [];
  const keep = (s: string, inline = false) => `${inline ? "" : "\n\n"}\uE000${kept.push(s) - 1}\uE001${inline ? "" : "\n\n"}`;
  let html = content
    .replace(/\r\n?/g, "\n")
    .replace(/[\uE000\uE001]/g, "")
    .replace(/\[(code|sourcecode)([^\]]*)\]([\s\S]*?)\[\/\1\]/gi, (_all, _tag, attrs: string, code: string) => keep(`<pre><code class="language-${/lang(?:uage)?=["']?([\w+#-]+)/i.exec(attrs)?.[1] ?? "text"}">${code.replace(/^\n|\s+$/g, "").replace(/</g, "&lt;")}</code></pre>`))
    .replace(/<pre\b[\s\S]*?<\/pre\s*>/gi, (s) => keep(s))
    .replace(/<code\b[\s\S]*?<\/code\s*>/gi, (s) => keep(s, true))
    .replace(/<(script|style|noscript|template)\b[\s\S]*?<\/\1\s*>/gi, (_all, tag: string) => {
      if (tag.toLowerCase() === "script") notes.add("A script was left out.");
      return "";
    });
  html = shortcodes(html, opts, lost);
  let out = "";
  if (/<!-- wp:/.test(html)) {
    // Block editor: only text outside every block still needs its paragraphs made.
    let depth = 0;
    let at = 0;
    const flush = (to: number) => {
      const part = html.slice(at, to);
      out += depth === 0 ? autop(part) : part;
    };
    for (const m of html.matchAll(/<!-- (\/?)wp:([\w/-]+)[\s\S]*?(\/)?-->/g)) {
      flush(m.index);
      at = m.index + m[0].length;
      if (m[3]) {
        const name = m[2]!.replace(/^core\//, "");
        if (!QUIET_BLOCKS.test(name)) lost.add(`${name} block`);
      } else depth = Math.max(0, depth + (m[1] ? -1 : 1));
    }
    flush(html.length);
  } else out = autop(html);
  return out.replace(/<p>\s*(\uE000\d+\uE001)\s*<\/p>/g, (all, k: string) => (kept[Number(k.slice(1, -1))]!.startsWith("<pre") ? k : all)).replace(/\uE000(\d+)\uE001/g, (_all, n) => kept[Number(n)] ?? "");
}

/* ── Tree stage ────────────────────────────────────────────────────── */

const SUP = "⁰¹²³⁴⁵⁶⁷⁸⁹", SUB = "₀₁₂₃₄₅₆₇₈₉";
const IMAGE_FILE = /\.(jpe?g|png|gif|webp|avif|svg|bmp|tiff?)$/i;
const URL_ONLY = /^https?:\/\/[^\s<>"]+$/;

/** "https://www.youtube.com/embed/ID?x=1" → the page a person can open, with a name for the link. */
export function videoLink(src: string): { href: string; label: string } | null {
  let u: URL;
  try {
    u = new URL(src, "https://x.invalid");
  } catch {
    return null;
  }
  if (!/^https?:$/.test(u.protocol) || u.hostname === "x.invalid") return null;
  const host = u.hostname.replace(/^www\./, "");
  const yt = /^(youtube(-nocookie)?\.com|m\.youtube\.com)$/.test(host) ? (/^\/(?:embed|shorts|live)\/([\w-]{6,})/.exec(u.pathname)?.[1] ?? u.searchParams.get("v")) : host === "youtu.be" ? u.pathname.slice(1) : null;
  if (yt && yt !== "videoseries") return { href: `https://www.youtube.com/watch?v=${yt}`, label: "Watch the video on YouTube" };
  const vimeo = /vimeo\.com$/.test(host) ? /(\d{6,})/.exec(u.pathname)?.[1] : null;
  if (vimeo) return { href: `https://vimeo.com/${vimeo}`, label: "Watch the video on Vimeo" };
  return { href: u.href, label: `Open on ${host}` };
}

const realSrc = (n: Element) => {
  for (const k of ["dataSrc", "dataLazySrc", "dataOriginal", "src"]) {
    const v = str(n.properties[k]).trim();
    if (v && !/^data:/i.test(v)) return v;
  }
  return "";
};
/** The picture of `<img>` or `<a><img></a>`. */
const pictureOf = (n: unknown): Element | null => {
  if (isEl(n, "img")) return n;
  if (!isEl(n, "a", "picture", "span", "strong", "em")) return null;
  const kids = n.children.filter((c) => !blank(c) && !isEl(c, "source"));
  return kids.length === 1 ? pictureOf(kids[0]) : null;
};

function clean(tree: Root, opts: ConvertOptions, notes: Set<string>) {
  // Headings get new ids from their text: links inside the page must follow.
  const anchors = new Map<string, string>();
  visit(tree, "element", (n: Element) => {
    const slug = /^h[1-6]$/.test(n.tagName) ? slugify(toString(n)) : "";
    if (!slug) return;
    const inner: string[] = [str(n.properties["id"])];
    visit(n, "element", (c: Element) => void inner.push(str(c.properties["id"]), str(c.properties["name"])));
    for (const id of inner) if (id) anchors.set(id, slug);
  });

  visit(tree, (n, index, parent) => {
    if (!parent || index == null) return;
    const kids = parent.children as RootContent[];
    const swap = (...next: RootContent[]) => {
      kids.splice(index, 1, ...next);
      return [SKIP, index] as [typeof SKIP, number];
    };
    if (n.type === "comment" || n.type === "doctype") return swap();
    if (n.type === "text") {
      n.value = n.value.replace(/\u00a0/g, " ").replace(/\u200b/g, "");
      return;
    }
    if (n.type !== "element") return;
    const href = str(n.properties["href"]);
    switch (n.tagName) {
      case "form": case "input": case "select": case "textarea": case "button":
        notes.add("A form was left out.");
        return swap();
      case "svg": case "object": case "embed": case "canvas": case "map":
        return swap();
      case "iframe": {
        const v = videoLink(realSrc(n));
        if (!v) return swap();
        notes.add("An embedded frame became a link.");
        return swap(el("p", {}, [el("a", { href: v.href }, [txt(str(n.properties["title"]).replace(/^YouTube video player$/i, "") || v.label)])]));
      }
      case "video": case "audio": {
        const src = realSrc(n) || realSrc((n.children.find((c) => isEl(c, "source")) as Element) ?? el("source", {}));
        if (!src) return swap();
        notes.add(`A${n.tagName === "audio" ? "n audio player" : " video player"} became a link to the file.`);
        return swap(el("p", {}, [el("a", { href: src }, [txt(n.tagName === "audio" ? "Listen to the recording" : "Watch the video")])]));
      }
      case "h1":
        n.tagName = "h2";
        return;
      case "sup": case "sub": {
        const fn = str(n.properties["dataFn"]);
        if (fn) return swap(txt(`\uE002${fn}\uE003`));
        const value = toString(n).trim();
        if (/^\d+$/.test(value) && !n.children.some((c) => isEl(c, "a"))) return swap(txt([...value].map((d) => (n.tagName === "sup" ? SUP : SUB)[Number(d)]).join("")));
        return;
      }
      case "a": {
        const kidsOf = n.children.filter((c) => !blank(c));
        const picture = kidsOf.length === 1 && isEl(kidsOf[0], "img");
        const path = href.split(/[?#]/)[0]!;
        if (!href || /^(javascript|data|vbscript):/i.test(href.trim())) return swap(...n.children);
        // A picture linked to its own file or attachment page: the picture alone says the same.
        if (picture && (IMAGE_FILE.test(path) || /attachment/.test(String(n.properties["rel"] ?? "")))) return swap(...n.children);
        if (classes(n).includes("wp-block-file__button")) return swap(); // a second link to the same file
        const rel = String(n.properties["rel"] ?? "");
        let to: string | null = href.trim();
        if (to.startsWith("#")) {
          const slug = anchors.get(safeDecode(to.slice(1)));
          to = slug ? `#${slug}` : null;
        }
        else to = opts.link ? opts.link(to) : to;
        if (to == null) return swap(...n.children);
        // Polaris reads these two from the link title.
        const mark = /sponsored/.test(rel) ? "sponsored" : /nofollow/.test(rel) && /^https?:/i.test(to) ? "nofollow" : "";
        n.properties = { href: to, ...(mark ? { title: mark } : {}) };
        return;
      }
      case "img": {
        const src = realSrc(n);
        const id = /wp-image-(\d+)/.exec(classes(n).join(" "))?.[1];
        const alt = str(n.properties["alt"]).trim() || (id ? (opts.images?.[id]?.alt ?? "") : "");
        if (classes(n).some((c) => /^(emoji|wp-smiley)$/.test(c))) return swap(txt(alt));
        if (!src || (Number(n.properties["width"]) === 1 && Number(n.properties["height"]) === 1)) return swap();
        n.properties = { src: opts.image ? opts.image(src, alt) : src, alt };
        return;
      }
      case "summary":
        n.tagName = "p";
        n.children = [el("strong", {}, n.children)];
        return;
      default:
        return;
    }
  });

  // Deepest first: a figure inside a gallery is settled before the gallery itself.
  const depthFirst = (node: Root | Element) => {
    for (const c of [...node.children]) if (isEl(c)) depthFirst(c);
    node.children = (node.children as RootContent[]).flatMap((c) => (isEl(c) ? tidy(c) : [c])) as never;
  };
  /** Two breaks in a row were meant as a new paragraph. */
  const paragraphs = (n: Element): Element[] => {
    const parts: ElementContent[][] = [[]];
    let breaks: ElementContent[] = [];
    for (const c of n.children) {
      if (isEl(c, "br") || (breaks.length && blank(c))) breaks.push(c);
      else {
        if (breaks.filter((b) => isEl(b)).length > 1) parts.push([]);
        else parts.at(-1)!.push(...breaks);
        breaks = [];
        parts.at(-1)!.push(c);
      }
    }
    return parts.filter((p) => p.some((c) => !blank(c))).map((p) => el("p", {}, p));
  };
  const tidy = (n: Element): RootContent[] => {
    const kids = n.children.filter((c) => !blank(c));
    switch (n.tagName) {
      case "figure": {
        const cap = kids.find((c) => isEl(c, "figcaption")) as Element | undefined;
        const caption = cap ? toString(cap).replace(/\s+/g, " ").trim() : "";
        const rest = kids.filter((c) => c !== cap);
        const url = toString(n).replace(caption, "").trim();
        if (classes(n).some((c) => /wp-block-embed/.test(c)) && URL_ONLY.test(url)) {
          const v = videoLink(url)!;
          return [el("p", {}, [el("a", { href: v.href }, [txt(caption || v.label)])])];
        }
        const pics = rest.map((c) => (isEl(c, "p", "div") && c.children.filter((x) => !blank(x)).length === 1 ? c.children.find((x) => !blank(x))! : c));
        if (pics.length === 1 && pictureOf(pics[0])) {
          if (caption) pictureOf(pics[0])!.properties["title"] = caption;
          return [el("p", {}, [pics[0]!])];
        }
        return [...rest, ...(cap && caption ? [el("p", {}, cap.children)] : [])];
      }
      case "p": {
        if (!kids.length) return [];
        const only = kids.length === 1 ? kids[0]! : null;
        if (only?.type === "text" && URL_ONLY.test(only.value.trim())) {
          const v = videoLink(only.value.trim())!;
          return [el("p", {}, [el("a", { href: v.href }, [txt(/^Watch/.test(v.label) ? v.label : only.value.trim())])])];
        }
        if (only && pictureOf(only)) return [n];
        // Pictures floating in a paragraph get their own line, so they show at full width.
        const pics = n.children.filter((c) => pictureOf(c));
        if (!pics.length) return paragraphs(n);
        n.children = n.children.filter((c) => !pics.includes(c));
        while (n.children[0] && (blank(n.children[0]) || isEl(n.children[0], "br"))) n.children.shift();
        while (n.children.at(-1) && (blank(n.children.at(-1)!) || isEl(n.children.at(-1), "br"))) n.children.pop();
        return [...pics.map((c) => el("p", {}, [c])), ...(n.children.length ? [n] : [])];
      }
      case "h2": case "h3": case "h4": case "h5": case "h6": {
        if (!toString(n).trim()) return n.children.filter((c) => pictureOf(c)).map((c) => el("p", {}, [c]));
        n.children = n.children.flatMap((c) => (isEl(c, "strong", "b", "span") ? c.children : isEl(c, "br") ? [txt(" ")] : [c]));
        return [n];
      }
      case "strong": case "b": case "em": case "i": case "del": case "s": {
        // "<b>Word </b>next": Markdown needs the space outside the marks.
        if (!kids.length) return n.children;
        const first = n.children[0], last = n.children.at(-1);
        const before = first?.type === "text" ? /^\s*/.exec(first.value)![0] : "";
        if (before && first?.type === "text") first.value = first.value.trimStart();
        const after = last?.type === "text" ? /\s*$/.exec(last.value)![0] : "";
        if (after && last?.type === "text") last.value = last.value.trimEnd();
        return [...(before ? [txt(" ")] : []), n, ...(after ? [txt(" ")] : [])];
      }
      case "ul": {
        // Older gallery blocks are lists of pictures.
        const pics = kids.map((li) => (isEl(li, "li") ? li.children.filter((c) => !blank(c)) : []));
        return pics.length && pics.every((p) => p.length === 1 && pictureOf(isEl(p[0], "p") ? p[0].children[0] : p[0])) ? pics.map((p) => (isEl(p[0], "p") ? p[0] : el("p", {}, p))) : [n];
      }
      case "table": {
        // A Markdown table needs a header row: without one, the first row takes that place.
        let row: Element | undefined;
        let head = false;
        visit(n, "element", (c: Element) => {
          if (c.tagName === "th") head = true;
          if (c.tagName === "tr") row ??= c;
        });
        if (!head) for (const c of row?.children ?? []) if (isEl(c, "td")) c.tagName = "th";
        return [n];
      }
      default:
        return [n];
    }
  };
  depthFirst(tree);
}

const parse = unified().use(rehypeParse, { fragment: true });
const write = unified()
  .use(rehypeRemark)
  .use(remarkGfm, { tablePipeAlign: false })
  .use(remarkStringify, { bullet: "-", rule: "-", listItemIndent: "one", resourceLink: true, fences: true });

function convert(html: string, opts: ConvertOptions, notes: Set<string>) {
  const tree = parse.parse(html) as Root;
  clean(tree, opts, notes);
  return write.stringify(write.runSync(tree) as never).trim();
}

export function htmlToMarkdown(content: string, opts: ConvertOptions = {}): { markdown: string; notes: string[] } {
  const notes = new Set<string>();
  const lost = new Set<string>();
  let markdown = convert(toHtml(content, opts, lost, notes), opts, notes);
  const order: string[] = [];
  markdown = markdown.replace(/\uE002([^\uE003]*)\uE003/g, (_all, id: string) => `[^${(order.includes(id) ? order.indexOf(id) : order.push(id) - 1) + 1}]`);
  if (order.length) {
    let list: { id?: unknown; content?: unknown }[] = [];
    try {
      const v = JSON.parse(opts.footnotes || "[]") as unknown;
      if (Array.isArray(v)) list = v;
    } catch {
      /* named below */
    }
    order.forEach((id, n) => {
      const text = convert(str(list.find((f) => f?.id === id)?.content), opts, notes).replace(/\s*\n\s*/g, " ");
      if (!text) notes.add("The text of a footnote is missing in the export.");
      markdown += `\n\n[^${n + 1}]: ${text || "…"}`;
    });
  }
  if (lost.delete("")) notes.add("A gallery has pictures that are not in the export file.");
  if (lost.size) notes.add(`Left out, because it needs a WordPress plugin or theme: ${[...lost].slice(0, 8).join(", ")}${lost.size > 8 ? " and more" : ""}.`);
  return { markdown, notes: [...notes] };
}

/** The opening words of a text, cut at a sentence or a word: the excerpt WordPress would have made. */
export function firstWords(markdown: string, max = 180) {
  const para = markdown.split(/\n{2,}/).find((p) => !/^[*+-] /.test(p) && /^[\p{L}\p{N}"“„'‘*_[(]/u.test(p) && !/^\[[^\]]*\]\([^)]*\)$/.test(p)) ?? "";
  const text = para.replace(/!?\[([^\]]*)\]\([^)]*\)/g, "$1").replace(/\[\^\d+\]/g, "").replace(/\\([^\w\s])/g, "$1").replace(/\\\n/g, " ").replace(/[*_`]+/g, "").replace(/\s+/g, " ").trim();
  if (text.length <= max) return text;
  const cut = text.slice(0, max);
  const stop = Math.max(cut.lastIndexOf(". "), cut.lastIndexOf("? "), cut.lastIndexOf("! "));
  return stop > max * 0.5 ? cut.slice(0, stop + 1) : `${cut.slice(0, cut.lastIndexOf(" "))}…`;
}
