// The roles map (#88). Draws the places the page sends (already filtered on the server) over the self-hosted UK
// basemap. Libraries load only when the map is opened, from this site. Clicking or pressing Enter on a place asks the
// page for its roles; nothing else about the roles reaches the browser here.

const libs = [
    ["css", "/lib/leaflet/leaflet.css"],
    ["js", "/lib/leaflet/leaflet.js"],
    ["js", "/lib/leaflet.markercluster/leaflet.markercluster.js"],
    ["js", "/lib/protomaps-leaflet/protomaps-leaflet.js"],
];
let loading;

function load([kind, src]) {
    return new Promise((resolve, reject) => {
        const el = kind === "css" ? Object.assign(document.createElement("link"), { rel: "stylesheet", href: src })
                                  : Object.assign(document.createElement("script"), { src, async: false });
        el.onload = resolve;
        el.onerror = () => reject(new Error(`Couldn't load ${src}`));
        document.head.appendChild(el);
    });
}

function loadLibraries() {
    loading ??= (async () => { for (const lib of libs) await load(lib); })();
    return loading;
}

const maps = new WeakMap();
const reducedMotion = () => window.matchMedia("(prefers-reduced-motion: reduce)").matches;
const uk = [[49.8, -8.7], [60.9, 2.0]];
const metresPerMile = 1609.344;

const escape = text => text.replace(/[&<>"']/g, c => `&#${c.charCodeAt(0)};`);
const roles = n => `${n} ${n === 1 ? "role" : "roles"}`;

/** Creates the map in `element`. `page` is the .NET component, told which place was chosen. */
export async function create(element, page, tilesUrl) {
    await loadLibraries();
    const L = window.L;
    const animate = !reducedMotion();
    const map = L.map(element, {
        // The wheel scrolls the page, not the map (the buttons, keys, double-click and pinch zoom it).
        keyboard: true, scrollWheelZoom: false, zoomSnap: 0.5, minZoom: 5, maxZoom: 15, maxBounds: [[47, -14], [63, 6]],
        zoomAnimation: animate, fadeAnimation: animate, markerZoomAnimation: animate,
    }).fitBounds(uk);
    map.attributionControl.setPrefix('<a href="https://leafletjs.com">Leaflet</a>');

    // The basemap: drawn from vector tiles in our own file; past zoom 12 its tiles are enlarged (maxDataZoom).
    const basemap = window.protomapsL.leafletLayer({
        url: tilesUrl, flavor: "light", lang: "en", maxDataZoom: 12,
        attribution: '<a href="https://protomaps.com">Protomaps</a> © <a href="https://openstreetmap.org/copyright">OpenStreetMap contributors</a>',
    });
    // A flavour brings its own grey background (its backgroundColor option is ignored then). The light theme's sea
    // instead, so the area outside the UK extract reads as sea.
    basemap.backgroundColor = "#80deea";
    basemap.addTo(map);

    const places = L.markerClusterGroup({
        showCoverageOnHover: false, maxClusterRadius: 48, animate, spiderfyOnMaxZoom: false,
        zoomToBoundsOnClick: true,
        iconCreateFunction: cluster => {
            const children = cluster.getAllChildMarkers();
            const total = children.reduce((sum, m) => sum + m.options.roles, 0);
            return L.divIcon({
                className: "map-cluster", iconSize: [46, 46],
                html: `<span aria-hidden="true">${total}</span><span class="visually-hidden">${roles(total)} in ${children.length} places. Press Enter to zoom in.</span>`,
            });
        },
    }).addTo(map);

    // Enter or Space on a place or a group acts as a click: lists the place's roles, or zooms into the group.
    // (Leaflet's own Enter handling didn't fire for these icons in testing.)
    element.addEventListener("keydown", e => {
        const icon = e.target.closest?.(".map-pin, .map-cluster");
        if (!icon || (e.key !== "Enter" && e.key !== " ")) return;
        e.preventDefault();
        icon.click();
    });

    const state = { map, places, page, markers: new Map(), visitor: null, fitted: false };
    maps.set(element, state);
    return true;
}

/** Shows these places (and the visitor's place and radius, if set), replacing what was there. */
export function show(element, markers, visitor) {
    const state = maps.get(element);
    if (!state) return;
    const L = window.L;
    state.places.clearLayers();
    state.markers.clear();
    for (const p of markers) {
        const marker = L.marker([p.lat, p.lon], {
            keyboard: true, roles: p.roles, title: `${p.name}: ${roles(p.roles)}`,
            icon: L.divIcon({
                className: "map-pin", iconSize: [36, 36],
                html: `<span aria-hidden="true">${p.roles}</span><span class="visually-hidden">${escape(p.name)}: ${roles(p.roles)}. Press Enter to list them.</span>`,
            }),
        });
        marker.on("click", () => state.page.invokeMethodAsync("ShowPlace", p.key));
        state.places.addLayer(marker);
        state.markers.set(p.key, marker);
    }

    state.visitor?.remove();
    state.visitor = null;
    if (visitor) {
        state.visitor = L.layerGroup([
            L.circle([visitor.lat, visitor.lon], { radius: visitor.miles * metresPerMile, className: "map-radius", interactive: false }),
            L.circleMarker([visitor.lat, visitor.lon], { radius: 7, className: "map-visitor", interactive: false }),
        ]).addTo(state.map);
    }

    // Frame what matters: the visitor's radius, else the places, else the UK.
    const bounds = visitor ? state.visitor.getLayers()[0].getBounds()
        : markers.length ? L.latLngBounds(markers.map(p => [p.lat, p.lon])).pad(0.15) : L.latLngBounds(uk);
    state.map.fitBounds(bounds, { animate: state.fitted && !reducedMotion(), maxZoom: 11 });
    state.fitted = true;
}

/** Tells the map its box changed size (the roles panel opened or closed beside it). */
export function resize(element) {
    maps.get(element)?.map.invalidateSize({ pan: true, animate: !reducedMotion() }); // keeps the same centre
}

/** Puts keyboard focus back on a place's marker (after its list is closed), opening its group if needed. */
export function focusPlace(element, key) {
    const state = maps.get(element);
    const marker = state?.markers.get(key);
    if (!marker) return;
    state.places.zoomToShowLayer(marker, () => marker.getElement()?.focus());
}

/** Frees the map when the page leaves the map view. */
export function dispose(element) {
    maps.get(element)?.map.remove();
    maps.delete(element);
}
