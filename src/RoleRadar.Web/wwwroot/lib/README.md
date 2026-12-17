# Bundled map libraries (F1.4, #88)

These are served from this site, never from a CDN, so the Content-Security-Policy stays `script-src 'self'`. They load
only when the roles map is opened (`js/map.js`). Each folder keeps the library's licence next to it.

| Folder | Library | Version | Licence | Source (each tarball checked against the npm registry's `dist.integrity`) |
|---|---|---|---|---|
| `leaflet/` | Leaflet | 1.9.4 | BSD-2-Clause | registry.npmjs.org/leaflet/-/leaflet-1.9.4.tgz: `dist/leaflet.js`, `dist/leaflet.css`, `dist/images/`, `LICENSE` |
| `leaflet.markercluster/` | Leaflet.markercluster | 2.0.0 (peer: leaflet ^1.9.0) | MIT | registry.npmjs.org/leaflet.markercluster/-/leaflet.markercluster-2.0.0.tgz: `dist/leaflet.markercluster-global.js`, renamed. The package has no licence file, so `LICENSE` is the repository's `MIT-LICENCE.txt` at tag v2.0.0 |
| `protomaps-leaflet/` | protomaps-leaflet | 5.1.0 | BSD-3-Clause | registry.npmjs.org/protomaps-leaflet/-/protomaps-leaflet-5.1.0.tgz: `dist/protomaps-leaflet.js`. The package has no licence file and the repository has no version tags, so `LICENSE` comes from github.com/protomaps/protomaps-leaflet (main); it matches the package's `license` field |

Markercluster's default stylesheet isn't used, because the map draws its own cluster icons (`app.css`, `.map-cluster`).

To update a library: download the tarball from the registry, check it against the registry's `dist.integrity`, copy the
same files, update this table, and check the map in a browser on desktop and phone.
