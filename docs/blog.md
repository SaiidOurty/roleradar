# The blog (Polaris CMS)

Articles are written and published in Polaris CMS (#152), at https://roleradar.uk/studio. The site shows them on
`/blog`, `/blog/{slug}` and `/blog/category/{key}`, lists them in its own sitemap.xml and llms.txt, and serves
Polaris's RSS feed at `/blog/rss.xml`.

## How it fits together

- The `roleradar-polaris` service (`polaris/Dockerfile`) runs the vendored server on the app's private network, with its own
  PostgreSQL database. It has no public domain.
- The web app passes `/studio`, `/api/cms`, `/api/mcp`, `/api/cron`, `/media` and `/_polaris` to it (`UsePolaris()`
  in Program.cs), so the admin, the publishing API and uploaded images all live on roleradar.uk.
- The site reads posts with `PolarisClient`, sending `Polaris:ContentKey`. Answers are cached for a minute and
  cleared when a post is saved.
- If Polaris is down, the rest of the site works; `/blog` answers 503 with a short note and the sitemap leaves the
  articles out until it is back.

## Settings

| Where | Setting |
|---|---|
| `polaris/polaris.config.json` | site name and address, the blog's labels, categories, author, and the pages Polaris suggests as internal links |
| Coolify env (polaris) | `POLARIS_DATABASE_URL`, `POLARIS_ADMIN_USERNAME`, `POLARIS_ADMIN_PASSWORD`, `POLARIS_SESSION_SECRET`, `POLARIS_CONTENT_KEY` |
| Coolify env (web) | `POLARIS_CONTENT_KEY` (the same value) |

A category added in the config needs a redeploy. Category pages stay `noindex` until they hold three posts.

## Publishing from a script or an agent

Create an API key in the admin (API Keys), then follow `vendor/polaris/docs/agents.md` (API) or connect an agent to
`https://roleradar.uk/api/mcp`. Keep keys in environment variables; never commit them.

## Running it locally

Fill in the `POLARIS_*` values in `.env` (see `.env.example`), then `docker compose --profile cms up --build`.
