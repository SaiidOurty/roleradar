// F3 (#33): the roles a visitor picked to compare, kept in this browser only (localStorage), at most 4. The comparison
// itself is the /compare?roles=… address; this only remembers the picks between role pages.
(() => {
    const key = "roleradar.compare", max = 4;
    const read = () => { try { return (JSON.parse(localStorage.getItem(key)) || []).filter(k => typeof k === "string").slice(0, max); } catch { return []; } };
    const write = keys => { try { localStorage.setItem(key, JSON.stringify(keys.slice(0, max))); } catch { /* storage off: the link still works */ } };
    const href = keys => "/compare?roles=" + encodeURIComponent(keys.join(","));

    function sync() {
        const keys = read();
        const page = document.querySelector("[data-compare-page]");
        if (page) {
            // Round 4, PR 13: an address naming no roles (plain /compare) never wipes the picks: it opens them. Only an
            // address with roles=, which every Remove link has (roles= with nothing after it for the last one), is saved.
            if (page.dataset.compareAsked !== "true") { if (keys.length > 0) location.replace(href(keys)); return; }
            write(page.dataset.comparePage.split(",").filter(Boolean));
            return;
        }
        // "Compare (2)" on role lists and role pages once something is picked (round 4, PR 13).
        document.querySelectorAll("[data-compare-count]").forEach(link => {
            link.hidden = keys.length === 0;
            link.href = href(keys);
            link.textContent = `Compare (${keys.length})`;
        });
        document.querySelectorAll("[data-compare-add]").forEach(button => {
            const own = button.dataset.compareAdd, has = keys.includes(own);
            button.textContent = has ? "Remove from compare" : "Compare";
            button.setAttribute("aria-pressed", has ? "true" : "false");
            button.disabled = !has && keys.length >= max;
            const link = button.parentElement.querySelector("[data-compare-link]");
            const status = button.parentElement.querySelector("[data-compare-status]");
            const others = keys.filter(k => k !== own);
            if (link) { link.href = href(has ? keys : [...others, own].slice(0, max)); link.textContent = keys.length >= 2 && has ? `Compare ${keys.length} roles` : "Compare roles"; link.hidden = !has || keys.length < 2; }
            // The count link is for the other picks: hidden here once this role's own "Compare N roles" link shows them.
            const count = button.parentElement.querySelector("[data-compare-count]");
            if (count && link && !link.hidden) count.hidden = true;
            if (status) status.textContent = has ? (keys.length < 2 ? "Added. Open another role and press Compare." : `${keys.length} of ${max} roles picked.`)
                : keys.length >= max ? `You've picked ${max} roles: remove one to add this.` : `Put this role side by side with up to ${max - 1} others.`;
        });
    }

    document.addEventListener("click", e => {
        const button = e.target.closest("[data-compare-add]");
        if (!button) return;
        const own = button.dataset.compareAdd, keys = read();
        write(keys.includes(own) ? keys.filter(k => k !== own) : [...keys, own]);
        sync();
    });
    sync();
    // Blazor swaps pages in place (enhanced navigation): sync the next role page too.
    if (window.Blazor?.addEventListener) Blazor.addEventListener("enhancedload", sync);
    else document.addEventListener("DOMContentLoaded", () => window.Blazor?.addEventListener?.("enhancedload", sync));
})();
