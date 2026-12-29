# The roles map's basemap: serving and replacing it (F1.4, #88)

The map view reads one file, `uk.pmtiles` (about 306 MB), in byte ranges from `/map/uk.pmtiles`. The file stays out
of git and out of the Docker image, so deploys stay small. It lives on the server and is mounted into the container.

- **Setting:** `RoleRadar__MapFile` is the file's path inside the container, `/data/map/uk.pmtiles`.
- **Without the file:** if the setting is unset, or the file is missing or isn't a PMTiles archive, the Map option is
  hidden, one warning is logged (`Map file … is missing: the map view is hidden; the role list is unaffected`) and the
  rest of the site works as before. The file is re-checked at most once a minute, so a new file is picked up without a
  restart.
- **Reads are limited.** The file can't be downloaded whole:
  - a GET without a `Range` header is refused (400);
  - so is a range over 4 MiB, or several ranges at once. The largest tile is 252 KB;
  - HEAD still works, for checks.

  Each visitor (client IP) gets 1,200 reads a minute, after which they get 429 until the minute ends. A typical visit
  (open the map, zoom into a city) makes about 100 reads; a deliberately busy minute of zooming and panning peaked at
  519 (measured 2026-12-17).
- **How it's built:** see `tools/basemap/README.md` for the build date, the UK outline and the exact command.

## Where the setting and the mount live

Since round 4, PR 08 the web app is its own Coolify app, `roleradar-web` (docs/deploys.md), so both are in its Coolify
settings, recorded in `deploy/roleradar-web.env`:

- the server folder `/srv/roleradar/map` is a directory mount at `/data/map` in the container (the app only reads it);
- `RoleRadar__MapFile` is set to `/data/map/uk.pmtiles`.

The `map-fetch` step that puts the file there stays in `docker-compose.coolify.yml`. Docker creates the server folder on the first deploy if it doesn't exist yet. Until
the file is in place the site runs as before, without the Map option, and logs the warning once.

For a local run (`dotnet run`), set `RoleRadar__MapFile` to the file's full path.

## How the file gets onto the server (#98)

No server login is needed. The file is published as a GitHub release asset, and a one-off `map-fetch` step in
`docker-compose.coolify.yml` runs on every deploy:

1. If `/srv/roleradar/map/uk.pmtiles` already has the expected SHA-256, it logs `Map file already in place` and exits.
2. Otherwise it downloads the release asset to `uk.pmtiles.downloading` and checks its SHA-256.
3. If the checksum matches, it swaps the file in with a rename, so the app never reads half a file, and logs `Map file in place`.
4. If it doesn't, it deletes the download, logs `Map file checksum mismatch: not used`, and exits with an error. The
   site is unaffected either way.

The step is excluded from Coolify's health check (`exclude_from_hc`, a Coolify-only key, which is why plain
`docker compose config` rejects the file), and the app's own mount stays read-only. The app picks the file up within
a minute, with no restart.

Current file: release `basemap-20261217`, 305,995,528 bytes, SHA-256
`fc0f89632125ad6a0eb9e7d444d15422fe5f1e8dfd942e52e962dd20f61263cc`.

## Replacing it with a new build

1. Build the new file (`tools/basemap/build.sh`) and note its SHA-256 (`sha256sum uk.pmtiles`, or on Windows
   `certutil -hashfile uk.pmtiles SHA256`).
2. Publish it as a new release, crediting OpenStreetMap (ODbL) and Protomaps as the first one does:
   `gh release create basemap-YYYYMMDD uk.pmtiles --title "UK basemap YYYY-MM-DD" --notes "..."`.
3. In a PR, update `url` and `sum` in the `map-fetch` step and the build date in `tools/basemap/README.md`.
4. Deploy. The step sees a different checksum, so it downloads the new file and swaps it in.

A file copied to the server by hand (`scp`) would be replaced by the release's file on the next deploy, so always
go through a release.

## Checking it

```sh
curl -sI https://SITE/map/uk.pmtiles                      # 200, Accept-Ranges: bytes, Content-Length about 306 MB
curl -s -r 0-6 https://SITE/map/uk.pmtiles; echo         # prints PMTiles (a 206 partial response)
curl -s -o /dev/null -w '%{http_code}\n' https://SITE/map/uk.pmtiles   # 400: a whole download is refused
```

Browsers cache the file for a day (`Cache-Control: max-age=86400`). A replaced file gets a new ETag, so visitors pick
it up within a day.

## Removing it

In a PR, remove the `map-fetch` step from `docker-compose.coolify.yml` and the `RoleRadar__MapFile` line from
`deploy/roleradar-web.env`; remove that setting in Coolify too, then deploy.
The Map option disappears and the "not configured" warning is logged. The file stays on the server's disk until someone
with a server login deletes `/srv/roleradar/map`.
