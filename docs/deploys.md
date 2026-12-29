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
- **Draining.** Told to stop, a copy keeps answering for `RoleRadar:ShutdownDrainSeconds` (5) before it shuts down, so
  requests the proxy still sends it during the hand-over get an answer. The proxy also retries a request that fails to
  connect (the retry labels below).
- **Migrations** run at start-up, before the copy is ready. They only add tables or columns, which the old copy
  ignores, so it keeps working against the new schema for the minute both run. A migration that drops or renames
  something must ship in two deploys: stop using it first, remove it in the next.

## The web app as its own Coolify app

Set up on 29 Dec 2026 as `roleradar-web`, in Coolify, in the same project and environment:

| Setting | Value |
|---|---|
| Source | this repo, branch `main`, build pack **Dockerfile** (`/Dockerfile`) |
| Port | `8080` |
| Health check | **off** in Coolify: its own check needs curl, which the image doesn't have, and fails every deploy. With it off, Coolify uses the image's `HEALTHCHECK` (bash asks `/health`) and still does a rolling update |
| Domains | `https://roleradar.uk`, `https://www.roleradar.uk`, `https://roleradar.75.119.130.52.sslip.io` |
| Network | "Connect to predefined network" on, so it reaches the databases and Polaris on `coolify` |
| Storage | a directory mount, `/srv/roleradar/map` → `/data/map` (Coolify's API offers no read-only option; the app only reads it) |
| Custom labels | Coolify's generated ones, plus those in `deploy/roleradar-web.labels`: the http-to-https redirect and a `retry` middleware on each https router, so a request that reaches a copy as it closes is sent again |
| Environment | as listed in `deploy/roleradar-web.env` (no secrets in the file: `${NAME}` marks a value set in Coolify) |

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

Done on 29 Dec 2026: the new app took the domains while the old one still ran (161 checks, none failed), then the
Compose app was deployed without `web`.

To undo: revert the PR that removed `web` from the Compose file, put the domains back on its `web` service, take them
off `roleradar-web` and redeploy both.

## Measured on the new app

A deploy of the new app on its test address, checked once a second: Coolify started the new copy, waited for its
health check (31 s) and removed the old one. 2 of 93 checks failed (about 7 s), as the old copy went. Draining on
stop and the proxy retry are for that gap.

## Checking a deploy

Request `/health` once a second through a deploy and count anything that isn't a 200. With the rolling update
there should be none.
