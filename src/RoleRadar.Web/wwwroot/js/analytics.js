// Google Analytics 4, only with the visitor's consent (#186). Nothing from Google loads until they press Accept on the
// cookie banner (or Turn on, on /cookies); Reject is stored and loads nothing, and a browser sending Global Privacy
// Control counts as Reject until the visitor says otherwise. Page addresses are sent without their query string, so
// searches and postcodes never leave the site. A click on an element with data-track is sent as a named event, with any
// data-track-* values as its parameters (#157). The choice is kept in localStorage under roleradar.analytics.
(() => {
    const me = document.currentScript;
    const id = me && me.dataset.measurementId;
    const domain = me && me.dataset.domain;
    if (!id || location.hostname !== domain) return;   // local and test runs show no banner and send nothing

    const KEY = "roleradar.analytics";
    const read = () => { try { return localStorage.getItem(KEY); } catch { return null; } };
    const write = choice => { try { localStorage.setItem(KEY, choice); } catch { } };
    const current = () => read() ?? (navigator.globalPrivacyControl ? "denied" : null);
    const clean = url => { try { const x = new URL(url, location.origin); return x.origin + x.pathname; } catch { return ""; } };

    window.dataLayer = window.dataLayer || [];
    function gtag() { window.dataLayer.push(arguments); }

    let started = false;
    let lastPage = "";
    const firstReferrer = clean(document.referrer);

    function start() {
        window["ga-disable-" + id] = false;
        if (started) { gtag("consent", "update", { analytics_storage: "granted" }); return; }
        started = true;
        gtag("consent", "default", { analytics_storage: "granted", ad_storage: "denied", ad_user_data: "denied", ad_personalization: "denied" });
        // Google's tag counts the page it loads on by itself, reading the address set here, so this comes before config.
        lastPage = clean(location.href);
        gtag("set", { page_location: lastPage, page_referrer: firstReferrer });
        gtag("js", new Date());
        gtag("config", id, { allow_google_signals: false, allow_ad_personalization_signals: false });
        const tag = document.createElement("script");
        tag.async = true;
        tag.src = "https://www.googletagmanager.com/gtag/js?id=" + encodeURIComponent(id);
        document.head.appendChild(tag);
    }

    function stop() {
        window["ga-disable-" + id] = true;
        if (started) gtag("consent", "update", { analytics_storage: "denied" });
        for (const cookie of document.cookie.split(";")) {
            const name = cookie.split("=")[0].trim();
            if (name === "_ga" || name.startsWith("_ga_"))
                for (const scope of ["", "; domain=" + domain, "; domain=." + domain])
                    document.cookie = name + "=; Max-Age=0; path=/" + scope;
        }
    }

    // A page reached by Blazor's enhanced navigation, which Google's tag doesn't see (its history events are off in the
    // stream settings, as they would send the address with its query string).
    function pageView() {
        if (!started || current() !== "granted") return;
        const page = clean(location.href);
        if (page === lastPage) return;   // a filter change on the same page is not a new page
        const referrer = lastPage || firstReferrer;
        gtag("set", { page_location: page, page_referrer: referrer });   // later events on this page use the clean address too
        gtag("event", "page_view", { page_location: page, page_referrer: referrer, page_title: document.title });
        lastPage = page;
    }

    function track(target) {
        const el = target.closest("[data-track]");
        if (!el || current() !== "granted") return;
        const params = {};
        for (const [key, value] of Object.entries(el.dataset))
            if (key.length > 5 && key.startsWith("track")) params[key.slice(5).toLowerCase()] = value;
        gtag("event", el.dataset.track, params);
    }

    const STATUS = {
        granted: "Google Analytics is on: you accepted it.",
        denied: "Google Analytics is off: you rejected it.",
        none: "Google Analytics is off until you choose.",
    };

    function show() {
        const choice = current();
        const banner = document.getElementById("consent");
        if (banner) banner.hidden = choice !== null;
        for (const el of document.querySelectorAll("[data-consent-status]")) el.textContent = STATUS[choice ?? "none"];
    }

    function choose(button) {
        const choice = button.dataset.consent === "granted" ? "granted" : "denied";
        write(choice);
        if (choice === "granted") start(); else stop();
        show();
    }

    document.addEventListener("click", e => {
        if (!(e.target instanceof Element)) return;
        const button = e.target.closest("[data-consent]");
        if (button) choose(button); else track(e.target);
    });

    // Blazor's enhanced navigation swaps pages without a full load; the banner keeps its state (data-permanent).
    window.Blazor?.addEventListener?.("enhancedload", () => { show(); pageView(); });

    if (current() === "granted") start();
    show();
})();
