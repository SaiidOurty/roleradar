// Copies text the page made to the visitor's clipboard. Nothing goes to the server.
export async function copy(text) {
    try { await navigator.clipboard.writeText(text); return true; }
    catch { return false; } // no clipboard permission, or an insecure page
}
