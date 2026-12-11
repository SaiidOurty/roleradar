// Roles the visitor has applied to, kept only in this browser's localStorage. Nothing is sent to the server.
const KEY = "roleradar.applied.v1";

export function load() {
    try { return localStorage.getItem(KEY) ?? "[]"; }
    catch { return "[]"; } // storage blocked (private mode, browser settings)
}

export function save(json) {
    try { localStorage.setItem(KEY, json); return true; }
    catch { return false; }
}

// Saves text as a file the visitor downloads; the text never leaves the browser.
export function download(name, text) {
    const url = URL.createObjectURL(new Blob([text], { type: "application/json" }));
    const link = Object.assign(document.createElement("a"), { href: url, download: name });
    document.body.append(link);
    link.click();
    link.remove();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
}
