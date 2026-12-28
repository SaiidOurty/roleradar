# Deploys without downtime

Round 4, PR 08. Measured on 28 Dec 2026, deploying `39b2535` with `/health` requested once a second: the site was
down for **43 seconds** (one request with no answer for 5 s, then 38 s of 503s). Coolify doesn't do rolling updates
for Docker Compose apps, and the site was one Compose app, so the old container stopped before the new one was ready.

The plan (option A): the web app becomes its **own Coolify app built from the `Dockerfile`**, which Coolify deploys
as a rolling update: it starts the new container, waits until its health check passes, moves traffic over, then
stops the old one. The CMS (Polaris) and the map download stay in the Compose app.

## What the app does so two copies can overlap

- **Ready means warm.** `/health` answers 503 until the analysis has been built once (`StartupReadiness`, marked by
  `SnapshotWarmUp`), so the new copy gets no visitors while it's cold. Locally it turns ready in about 5 seconds. A
  failed build still counts as started, so a copy whose database is briefly down still comes up and says so on its
  pages. After that `/health` checks nothing: a job board or database failing never takes a running copy off the air.
  `/health/details` is unchanged.
- **One poll at a time.** Each poll takes a PostgreSQL advisory lock (`IngestionLock`) first. While the old and new
  copies overlap, the one that doesn't get it logs "Another copy of the app is polling; skipping this poll." and
  tries at its next interval. The lock is released when the poll ends, or when a copy dies.
- **Migrations** run at start-up, before the copy is ready. They only add tables or columns, which the old copy
  ignores, so it keeps working against the new schema for the minute both run. A migration that drops or renames
  something must ship in two deploys: stop using it first, remove it in the next.

## The web app as its own Coolify app

Set up once, in Coolify, in the same project and environment:

| Setting | Value |
|---|---|
| Source | this repo, branch `main`, build pack **Dockerfile** (`/Dockerfile`) |
| Port | `8080` |
| Health check | on, path `/health`, port `8080` (the image's own `HEALTHCHECK` asks the same) |
| Domains | `https://roleradar.uk`, `https://www.roleradar.uk`, `https://roleradar.75.119.130.52.sslip.io` |
| Network | "Connect to predefined network" on, so it reaches the databases and Polaris on `coolify` |
| Volume | `/srv/roleradar/map` → `/data/map`, read-only |
| Custom labels | the five `roleradar-http-permanent` / `roleradar-https-permanent` labels from the Compose file |
| Environment | the `web` service's variables from `docker-compose.coolify.yml`, with the same values |

`Polaris__ServerUrl` becomes the Polaris container's name on the shared `coolify` network, since the two are no
longer in one Compose app.

### Switching over (one short outage, then none)

1. Take a database backup.
2. Create the new app with the settings above **without domains** and deploy it. Check it's healthy and its logs show
   it skipping or running a poll as expected.
3. Remove the domains from the Compose app's `web` service, add them to the new app, and redeploy both: this is the
   last deploy with an outage. Then check https://roleradar.uk/health, a role page, `/blog` and `/studio`.
4. Remove the `web` service from `docker-compose.coolify.yml` (a separate PR) so the Compose app runs only Polaris and
   the map download.

To undo: put the domains back on the Compose app's `web` service and redeploy it.

## Checking a deploy

Request `/health` once a second through a deploy and count anything that isn't a 200. With the rolling update
there should be none.
