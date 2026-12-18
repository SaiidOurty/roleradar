# The roles map's basemap: serving and uploading it (F1.4, #88)

The map view reads one file, `uk.pmtiles` (about 306 MB), in byte ranges from `/map/uk.pmtiles`. The file stays out
of git and out of the Docker image, so deploys stay small. It lives on the server and is mounted into the container.

- **Setting:** `RoleRadar__MapFile` is the file's path inside the container, `/data/map/uk.pmtiles`.
- **Without the file:** if the setting is unset, or the file is missing or isn't a PMTiles archive, the Map option is
  hidden, one warning is logged (`Map file … is missing: the map view is hidden; the role list is unaffected`) and the
  rest of the site works as before. The file is re-checked at most once a minute, so an upload is picked up without a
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

Production is a Docker Compose deployment: Coolify reads `docker-compose.coolify.yml` from the repo, so both are in
that file (#96), not in Coolify's settings:

- the server folder `/srv/roleradar/map` is mounted read-only at `/data/map` in the container;
- `RoleRadar__MapFile` is set to `/data/map/uk.pmtiles`.

Nothing needs adding in Coolify. Docker creates the server folder on the first deploy if it doesn't exist yet. Until
the file is uploaded the site runs as before, without the Map option, and logs the warning once.

For a local run (`dotnet run`), set `RoleRadar__MapFile` to the file's full path.

## Uploading or replacing the file

From the machine where `uk.pmtiles` was built (replace `SERVER` with the server's SSH login, e.g. `root@203.0.113.10`):

```sh
# 1. Create the folder once, readable by the container's non-root "app" user.
ssh SERVER 'mkdir -p /srv/roleradar/map && chmod 755 /srv/roleradar/map'

# 2. Upload under a temporary name, so the site never reads a half-copied file.
scp uk.pmtiles SERVER:/srv/roleradar/map/uk.pmtiles.uploading

# 3. Check that it arrived whole: the two checksums must match.
sha256sum uk.pmtiles
ssh SERVER 'sha256sum /srv/roleradar/map/uk.pmtiles.uploading'

# 4. Make it readable and swap it in. A rename on the same disk is atomic.
ssh SERVER 'chmod 644 /srv/roleradar/map/uk.pmtiles.uploading && mv /srv/roleradar/map/uk.pmtiles.uploading /srv/roleradar/map/uk.pmtiles'
```

On Windows without `sha256sum`, use `certutil -hashfile uk.pmtiles SHA256` for the local checksum.

Within a minute the Map option appears. Check it:

```sh
curl -sI https://SITE/map/uk.pmtiles                      # 200, Accept-Ranges: bytes, Content-Length about 306 MB
curl -s -r 0-6 https://SITE/map/uk.pmtiles; echo         # prints PMTiles (a 206 partial response)
curl -s -o /dev/null -w '%{http_code}\n' https://SITE/map/uk.pmtiles   # 400: a whole download is refused
```

Browsers cache the file for a day (`Cache-Control: max-age=86400`). A replaced file gets a new ETag, so visitors pick
it up within a day.

## Removing it

Delete `/srv/roleradar/map/uk.pmtiles` on the server. The Map option disappears within a minute and the warning is
logged.
