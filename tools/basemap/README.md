# UK basemap (F1.4, #88)

The roles map draws its background from one file, `uk.pmtiles`: an extract of a Protomaps daily build (OpenStreetMap
data). It is published as a GitHub release (`basemap-20261217`) and downloaded onto a volume on the server on deploy,
never put in git or the Docker image. `docs/map-tiles.md` covers how it is served and replaced.

| | |
|---|---|
| Live file built from | Protomaps daily build **20261217** (`https://build.protomaps.com/20261217.pmtiles`), basemap version 4.15.2, OpenStreetMap data as of 2026-12-17 04:00 UTC |
| Area | `uk.geojson`: a rough outline of Great Britain and Northern Ireland with a sea margin (not a rectangle, which would take in most of Ireland) |
| Zoom | 0–12 (the map enlarges zoom-12 tiles when zoomed in further) |
| Size | 305,995,528 bytes (306 MB); the ceiling is about 500 MB, and zoom 13 would be 659 MB |
| Tool | pmtiles 1.31.2 (go-pmtiles), checked against the release asset's SHA-256 digest |

The exact command:

```sh
pmtiles extract https://build.protomaps.com/20261217.pmtiles uk.pmtiles --region=tools/basemap/uk.geojson --maxzoom=12
```

`build.sh` runs it: first a `--dry-run` that reports the size, then the download if you confirm. Sizes measured on
the 20261217 build: zoom 10 is 53 MB, 11 is 131 MB, 12 is 306 MB, 13 is 659 MB and 14 is 1.3 GB.

A newer build changes only the map's background (roads, labels), not any role data, so there's no need to rebuild
often. Once or twice a year is plenty.
