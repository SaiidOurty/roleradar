# Bundled libraries (map: F1.4, #88; CV reader: round 3, CV1)

These are served from this site, never from a CDN, so the Content-Security-Policy stays `script-src 'self'`. They load
only when the roles map is opened (`js/map.js`) or a CV is read on /cv (`js/cv.js`). Each folder keeps the library's licence next to it.

| Folder | Library | Version | Licence | Source (each tarball checked against the npm registry's `dist.integrity`) |
|---|---|---|---|---|
| `leaflet/` | Leaflet | 1.9.4 | BSD-2-Clause | registry.npmjs.org/leaflet/-/leaflet-1.9.4.tgz: `dist/leaflet.js`, `dist/leaflet.css`, `dist/images/`, `LICENSE` |
| `leaflet.markercluster/` | Leaflet.markercluster | 2.0.0 (peer: leaflet ^1.9.0) | MIT | registry.npmjs.org/leaflet.markercluster/-/leaflet.markercluster-2.0.0.tgz: `dist/leaflet.markercluster-global.js`, renamed. The package has no licence file, so `LICENSE` is the repository's `MIT-LICENCE.txt` at tag v2.0.0 |
| `protomaps-leaflet/` | protomaps-leaflet | 5.1.0 | BSD-3-Clause | registry.npmjs.org/protomaps-leaflet/-/protomaps-leaflet-5.1.0.tgz: `dist/protomaps-leaflet.js`. The package has no licence file and the repository has no version tags, so `LICENSE` comes from github.com/protomaps/protomaps-leaflet (main); it matches the package's `license` field |
| `pdfjs/` | PDF.js (pdfjs-dist) | 6.5.438 | Apache-2.0 | registry.npmjs.org/pdfjs-dist/-/pdfjs-dist-6.5.438.tgz: `legacy/build/pdf.min.mjs`, `legacy/build/pdf.worker.min.mjs` (the legacy build, which also runs in browsers a few years old: round 4, PR 15), `LICENSE`. Used only to read a CV's text in the browser, with `isEvalSupported: false` |
| `mammoth/` | mammoth.js | 1.13.1 | BSD-2-Clause | registry.npmjs.org/mammoth/-/mammoth-1.13.1.tgz: `mammoth.browser.min.js`, `LICENSE`. Reads a DOCX CV's text in the browser |

Markercluster's default stylesheet isn't used, because the map draws its own cluster icons (`app.css`, `.map-cluster`).

To update a library: download the tarball from the registry, check it against the registry's `dist.integrity`, copy the
same files, update this table, and check the map (or /cv) in a browser on desktop and phone.
