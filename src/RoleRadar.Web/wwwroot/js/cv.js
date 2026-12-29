// Reads a CV's text in the browser for /cv (round 3, CV1). The file itself never leaves the browser: only the text
// runs (with where they sit on the page) go to the server, where they're checked in memory and not kept.
// PDF: pdf.js (Apache-2.0). DOCX: mammoth.js (BSD-2-Clause). Both served from this site (/lib, see its README).

const MaxBytes = 5 * 1024 * 1024;
export const MaxPages = 6;

let mammothLoading;
function loadMammoth() {
    return mammothLoading ??= new Promise((resolve, reject) => {
        const el = Object.assign(document.createElement("script"), { src: "/lib/mammoth/mammoth.browser.min.js", async: false });
        el.onload = () => resolve(window.mammoth);
        el.onerror = () => reject(new Error("Couldn't load the DOCX reader"));
        document.head.appendChild(el);
    });
}

async function readPdf(data) {
    const pdfjs = await import("/lib/pdfjs/pdf.min.mjs");
    pdfjs.GlobalWorkerOptions.workerSrc = "/lib/pdfjs/pdf.worker.min.mjs";
    const task = pdfjs.getDocument({ data, isEvalSupported: false, disableFontFace: true });
    const doc = await task.promise;
    const items = [];
    let width = 0, height = 0, firstPageImages = null;
    const imageOps = new Set([pdfjs.OPS.paintImageXObject, pdfjs.OPS.paintInlineImageXObject, pdfjs.OPS.paintImageMaskXObject]);
    const pages = Math.min(doc.numPages, MaxPages);
    for (let n = 1; n <= pages; n++) {
        const page = await doc.getPage(n);
        const view = page.getViewport({ scale: 1 });
        width = Math.max(width, view.width);
        height = Math.max(height, view.height);
        // Fonts are known only after the page's drawing steps are read: their names say whether text is bold.
        // They also say how many pictures page 1 has: a photo (CV2).
        try {
            const ops = await page.getOperatorList();
            if (n === 1) firstPageImages = ops.fnArray.filter(op => imageOps.has(op)).length;
        } catch { /* bold is only a fallback for headings, and the picture count is left unknown */ }
        const content = await page.getTextContent();
        for (const it of content.items) {
            if (!it.str || !it.str.trim()) continue;
            let bold = false;
            try { bold = /bold|black|heavy|semibold/i.test(page.commonObjs.get(it.fontName)?.name ?? ""); } catch { }
            const h = it.height || Math.abs(it.transform[3]) || 10;
            items.push({ text: it.str, x: it.transform[4], y: view.height - it.transform[5] - h, width: it.width, height: h, page: n, bold });
        }
        page.cleanup();
    }
    const total = doc.numPages;
    await task.destroy();
    return { kind: "Pdf", pages: total, pageWidth: width, pageHeight: height, items, firstPageImages };
}

async function readDocx(data) {
    const mammoth = await loadMammoth();
    const { value: html } = await mammoth.convertToHtml({ arrayBuffer: data });
    const body = new DOMParser().parseFromString(html, "text/html").body;
    const items = [];
    const firstPageImages = body.querySelectorAll("img").length;   // a DOCX has no pages here: every picture counts
    body.querySelectorAll("h1,h2,h3,h4,h5,h6,p,li").forEach((el, i) => {
        if (el.querySelector("p,li")) return;   // a list item holding paragraphs: the paragraphs are read instead
        const text = el.textContent.trim();
        if (!text) return;
        const strong = Array.from(el.querySelectorAll("strong,b")).map(s => s.textContent).join("").trim();
        const bold = /^H\d$/.test(el.tagName) || (strong.length > 0 && strong === text);
        items.push({ text: el.tagName === "LI" ? `• ${text}` : text, x: 0, y: i * 14, width: 0, height: 12, page: 1, bold });
    });
    return { kind: "Docx", pages: 1, pageWidth: 0, pageHeight: 0, items, firstPageImages };
}

// The chosen file's text runs as JSON bytes, which Blazor reads as a stream; or an error message as text.
export async function read(input) {
    const file = input?.files?.[0];
    if (!file) return new TextEncoder().encode(JSON.stringify({ error: "Choose a PDF or Word (.docx) file first." }));
    if (file.size > MaxBytes) return new TextEncoder().encode(JSON.stringify({ error: "That file is over 5 MB. A CV is usually well under 1 MB." }));
    const name = file.name.toLowerCase();
    const pdf = name.endsWith(".pdf");
    try {
        const data = new Uint8Array(await file.arrayBuffer());
        const result = name.endsWith(".pdf") ? await readPdf(data)
            : name.endsWith(".docx") ? await readDocx(data.buffer)
            : { error: "Choose a PDF or Word (.docx) file. Older .doc files: save as .docx or PDF first." };
        return new TextEncoder().encode(JSON.stringify(result));
    } catch (e) {
        return new TextEncoder().encode(JSON.stringify({ error: explain(e, pdf) }));
    }
}

// Round 4, PR 15: say which problem it was. pdf.js names its errors; an old browser fails to load or run the reader.
export function explain(e, pdf) {
    const name = e?.name ?? "";
    if (name === "PasswordException") return "This PDF has a password. Save a copy without one, then choose that copy.";
    if (name === "InvalidPDFException" || name === "FormatError" || name === "MissingPDFException")
        return "This file looks damaged, or isn't really a PDF. Save it again as a PDF from the program you wrote it in, or paste the text below.";
    if (e instanceof SyntaxError || e instanceof TypeError)
        return "Your browser couldn't run the file reader: it may be out of date. Update it or try another browser, or paste the text below.";
    return pdf
        ? "That PDF couldn't be read. Save it again from the program you wrote it in, or paste the text below."
        : "That Word file couldn't be read. Save it again as .docx or PDF, or paste the text below.";
}
