// Lists the visitor keeps in this browser's localStorage (applications, saved searches). Role Radar never stores them.
export function load(key) {
    try { return localStorage.getItem(key) ?? "[]"; }
    catch { return "[]"; } // storage blocked (private mode, browser settings)
}

export function save(key, json) {
    try { localStorage.setItem(key, json); return true; }
    catch { return false; }
}

// Asks the browser not to clear this site's storage when space runs low. Returns true when it agrees (or already had).
// Browsers decide for themselves; clearing site data by hand still removes the lists.
export async function persist() {
    try { return await navigator.storage?.persist?.() ?? false; }
    catch { return false; }
}
