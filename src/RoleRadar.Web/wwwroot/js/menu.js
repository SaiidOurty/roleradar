// The phone "More" panel is a native popover, so it opens and closes without this file. This only closes it once a
// page is picked: Blazor's enhanced navigation swaps the page without a reload, which would otherwise leave it open.
(() => {
    document.addEventListener("click", e => {
        if (e.target.closest?.("#more-menu a")) document.getElementById("more-menu")?.hidePopover?.();
    });
})();
