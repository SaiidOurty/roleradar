// The dark theme switch. The server already sent the page in the visitor's theme (from the roleradar.theme cookie), so
// this only handles the button: flip <html data-theme>, remember the choice for a year, and keep every switch's
// aria-pressed and the browser bar colour in step. Delegated from the document, so it keeps working across Blazor's
// enhanced page changes.
(() => {
    const root = document.documentElement;
    const bar = { light: "#dbf2f4", dark: "#17173a" };

    const isDark = () => root.dataset.theme === "dark";

    function sync() {
        const dark = isDark();
        document.querySelectorAll("[data-theme-toggle]").forEach(b => {
            b.setAttribute("aria-pressed", String(dark));
            b.setAttribute("aria-label", dark ? "Switch to the light theme" : "Switch to the dark theme");
        });
        document.querySelector('meta[name="theme-color"]')?.setAttribute("content", dark ? bar.dark : bar.light);
    }

    function remember(theme) {
        try {
            const secure = location.protocol === "https:" ? "; Secure" : "";
            document.cookie = `roleradar.theme=${theme}; Max-Age=${60 * 60 * 24 * 365}; Path=/; SameSite=Lax${secure}`;
        } catch { /* cookies blocked: the switch still works for this page */ }
    }

    document.addEventListener("click", e => {
        if (!e.target.closest?.("[data-theme-toggle]")) return;
        const theme = isDark() ? "light" : "dark";
        if (theme === "dark") root.dataset.theme = "dark"; else delete root.dataset.theme;
        remember(theme);
        sync();
    });

    sync();
    if (window.Blazor?.addEventListener) Blazor.addEventListener("enhancedload", sync);
    else document.addEventListener("DOMContentLoaded", () => window.Blazor?.addEventListener?.("enhancedload", sync));
})();
