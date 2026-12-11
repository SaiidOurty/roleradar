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

// Asks the browser not to clear this site's storage when space runs low. Returns true when it agrees (or already had).
// Browsers decide for themselves; clearing site data by hand still removes the list.
export async function persist() {
    try { return await navigator.storage?.persist?.() ?? false; }
    catch { return false; }
}
