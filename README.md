# Role Radar

**One real role, not six adverts.** Role Radar tracks UK tech job adverts over time, across 17 categories from .NET, Java and Python to data, AI, cyber security, DevOps, mobile and CRM platforms. It groups the same role advertised by several agencies, spots adverts re-posted to look new, estimates hidden salaries from similar adverts, checks each advertiser on Companies House and the Home Office register of visa sponsors, and gives every role a transparent 0–100 signal score.

**Live:** https://roleradar.75.119.130.52.sslip.io

![Roles on the radar, with category picker and visa sponsor filter](docs/dashboard.png)

## Why

Job hunting in UK tech means seeing the same vacancy again and again. Three agencies rewrite one bank's advert, a "new" posting has been up for twelve weeks, the salary is "competitive", and nothing says whether the employer can sponsor a visa or even still exists. Job boards don't show advert history. Role Radar builds that history itself and checks the advertisers against public registers.

| One role, three advertisers, register badges | An agency in liquidation |
|---|---|
| ![Role page with timeline, Companies House and visa sponsor badges](docs/role-badges.png) | ![Role page flagged for an agency in liquidation](docs/role-caution.png) |

![Insights: roles, pay, hidden salaries and visa sponsor share by category](docs/insights.png)

## Features

- **Categories.** Each advert goes into one of 17 categories (`src/RoleRadar.Core/Categories.cs`). A job family in the title decides first (security, AI, data, cloud, QA, mobile), then a language or platform, then the stack in the advert text, then the language search that found it; anything still unclear is general software. Role pages show which rule decided and the stack the adverts mention. Roles are grouped, scored and priced within their category, and off-topic results (recruiters, sales, CNC, product owners) are filtered out.
- **Duplicate detection.** Titles are normalised ("Snr C# Engineer" ≈ "Senior .NET Developer") and compared with Jaccard similarity. Advert text is compared with word 3-gram shingles. Matches are merged with union-find, and junior and senior roles are never merged.
- **Agency-aware grouping.** Agencies post many different jobs under one generic title and template. Same-advertiser adverts only merge when the text is a near-identical copy, and each advertiser's repeated boilerplate is ignored when comparing against others.
- **Repost detection.** The same advert published again by the same advertiser 7+ days later counts as a repost. Same-day copies in other towns are flagged as one job listed in several locations.
- **Companies House checks.** Advertisers are matched by exact registered name and re-checked monthly. Companies in liquidation or registered in the last six months lower a role's score; long-established direct employers raise it; an "employer" registered as a recruitment business is flagged. Dissolved companies are never matched, since a firm advertising today trades through a live one.
- **Visa sponsor badge.** Each new edition of the Home Office register of licensed sponsors (about 141,000 organisations, found through the GOV.UK content API) is matched against the advertisers. A role is marked when the employer advertises it itself and holds an A-rated Skilled Worker licence. Agencies, job boards and registered recruiters never count, because their licence covers their own staff. Includes a "Visa sponsors only" filter and a share per category on Insights.
- **Working pattern and contract terms.** Remote, hybrid (with office days) or office-based, contract or permanent, and IR35 status, read from the advert text with technology phrases like "hybrid cloud" ignored. Filters on the roles list, the API and RSS, and a "How roles are worked" card on Insights with pay by pattern.
- **Salary estimation.** A hidden salary is estimated as the p25–p75 range of comparable disclosed salaries. Each advertiser counts once, and day rates and job-board guesses are excluded.
- **Signal score.** Each role starts at 75. Every adjustment, such as direct employer, agency-only, multi-agency, reposts, age, hidden salary, company status or scam patterns, is shown with its reason.
- **Scam checks.** Rule-based detection of WhatsApp-only contact, upfront fees, crypto pay, personal email addresses and pressure tactics.
- **Check an advert.** Paste any advert, including from LinkedIn or Indeed, to run the scam checks and find the same role among the tracked adverts.
- **Role timeline.** Each role shows its history: first advert, each further advertiser, reposts and when it was last seen.
- **Places.** Reed's postcodes are turned into towns with [postcodes.io](https://postcodes.io), and the many spellings of a place are named one way: "London, UK", "City of London", "Farringdon, Central London" and "Islington" are all London.
- **Advertiser report cards.** Per recruiter or employer: adverts, roles, re-post rate, how often other advertisers chase the same role, how often the salary is hidden, and its Companies House status.
- **Market insights and history.** Skills in demand, pay by category, seniority, region and working pattern (role counts and quartiles; day rates in their own table) and visa sponsor share, for all of UK tech or one category, counted per role rather than per advert. A daily snapshot per category records the market over time.
- **AI explanation (optional).** Claude reads a role's adverts and returns structured JSON with the likely employer behind agency adverts, sector, real stack and what to check. Advert text is treated as untrusted input, results are cached per role, and daily and hourly caps limit spend.
- **JSON API and RSS.** `GET /api/categories`, `GET /api/stats?category=data`, `GET /api/roles?category=dotnet&minScore=70&mode=remote&sponsor=true`, `GET /api/history?category=python` and `GET /feed.xml` with the same filters, described at `/openapi/v1.json` and `/api-docs`. Rate limited and cached.
- **Status page.** `/status` shows connected sources, recent fetches, register checks and how fresh the analysis is.

## Security and performance

- Strict Content-Security-Policy and other hardening headers, HSTS, per-IP API rate limiting, only `http(s)` links accepted from job boards, input limits, and data-protection keys stored in the database.
- EF Core migrations, with automatic baselining of a database created before migrations existed.
- The analysis is served from memory and rebuilt in the background after each fetch, so pages never wait for it. Pairwise similarity runs on sorted integer token ids: 3,000 adverts are analysed in under a second.
- External registers are called politely: Companies House within its rate limit and only for advertisers due a recheck; the 11 MB sponsor register streamed once per published edition, keeping only the matches.
- Dependabot and a vulnerable-package check in CI.

## Stack

| Layer | Tech |
|---|---|
| UI | Blazor Web App (.NET 11, static SSR plus interactive server pages), hand-written CSS |
| Domain | `RoleRadar.Core`: pure C# with no dependencies; classification, clustering, scoring, salary estimation, register matching |
| Data | EF Core 11, PostgreSQL in production, SQLite locally and in tests |
| Ingestion | `BackgroundService` + `PeriodicTimer`, typed `HttpClient`s for Reed, Adzuna, Companies House, GOV.UK and postcodes.io |
| AI | Official Anthropic C# SDK, structured outputs (JSON schema), server-side refusal fallback |
| Ops | Docker multi-stage build, docker compose with Postgres, GitHub Actions CI, Coolify, `/health` and `/health/details` endpoints |

```
src/
  RoleRadar.Core/            domain logic, no I/O
  RoleRadar.Infrastructure/  EF Core, job-board and register clients, ingestion worker, Claude enricher, demo data
  RoleRadar.Web/             Blazor UI + minimal API
tests/
  RoleRadar.Tests/           xUnit: 237 tests (algorithms, categories, register matching, API parsing, SQLite storage)
```

## Run it

With no API keys, the app runs on a clearly labelled synthetic dataset that uses fictional companies.

```bash
dotnet run --project src/RoleRadar.Web        # http://localhost:5167, SQLite, demo data
dotnet test
```

The local SQLite file (`src/RoleRadar.Web/roleradar.db`) is created once and never gets tables added later, because only PostgreSQL uses migrations. After pulling a change that adds a table (for example F1.1's `place_locations`), delete that file and let the app recreate it. It only holds local data. If you skip this, the analysis fails with a "no such table" error.

With PostgreSQL and live data:

```bash
cp .env.example .env    # add a Reed key, optionally Adzuna, Companies House and Anthropic keys
docker compose up --build   # http://localhost:8080
```

| Setting | Env var | Notes |
|---|---|---|
| Reed key | `Reed__ApiKey` | Free at reed.co.uk/developers |
| Adzuna keys | `Adzuna__AppId`, `Adzuna__AppKey` | Optional, free at developer.adzuna.com |
| Companies House key | `CompaniesHouse__ApiKey` | Optional, free at developer.company-information.service.gov.uk; turns on advertiser checks |
| Claude key | `Claude__ApiKey` | Optional, powers "What is this job really?" |
| Database | `ConnectionStrings__RoleRadar` | `Host=...` uses PostgreSQL, anything else uses SQLite |

The visa sponsor register needs no key: it is read from GOV.UK whenever live data is being fetched.

## Deploy (Coolify)

Create a **Docker Compose** resource from this repo. Coolify builds the `web` service, generates `SERVICE_PASSWORD_POSTGRES` for the database, and routes your domain to port 8080. Set the API keys as environment variables.

### Health endpoints

| Endpoint | Answers | Use it for |
|---|---|---|
| `/health` | Is the process alive? Always 200 `Healthy` while it runs: it checks nothing outside the app | Docker's HEALTHCHECK, which Coolify and Traefik rely on. Never make it stricter: Traefik stops routing to an unhealthy container, so a job board outage would take the whole site offline |
| `/health/details` | Is the database reachable, and is new data arriving? JSON with each check's status and reason | An uptime monitor (e.g. UptimeRobot) and people |

`/health/details` returns **200** for Healthy and Degraded and **503** for Unhealthy.
- **Unhealthy:** any of these:
  - the database can't be reached;
  - no fetch has brought in data for 2 × `RoleRadar__IngestEveryHours` + 1 hour (13 hours by default);
  - a check failed or didn't answer within 5 seconds. This holds even when the database hangs. A request never waits longer. A read stuck on a hung database is shared by the requests that follow, not repeated, and ends when the database driver gives up (about a minute).
- **Degraded:** data is still fresh, but the latest fetch was Partial or Failed. Also Degraded: a new site whose first fetch failed, within its first 13 hours.
- **Healthy:** fresh data from a complete fetch. Also Healthy:
  - with no job board configured (demo data);
  - while the first fetch after starting is still due.

A monitor that alerts on the status code therefore **won't alert on Degraded**; those fetches show in the JSON and on `/status`.

Known design decisions, to revisit if they cause trouble:
- **Partial fetches never alert.** A fetch where at least one search worked counts as new data. A run of partial fetches stays Degraded (200) however long it lasts.
- **A fetch that found no adverts still counts as fresh data.** Freshness means the fetch worked, not that adverts arrived.
- **More log lines during problems.** ASP.NET logs every Unhealthy result as an error (`fail:`), and EF logs connection errors too. A monitor polling every 5 minutes therefore adds several `fail:` lines an hour during an outage, and Degraded results are logged as warnings.

## Data and ethics

- Adverts come from the official Reed API (and Adzuna's, when configured). LinkedIn and Indeed are **not** scraped.
- Only short snippets are stored, and every advert links back to its source.
- Company and sponsor data come from Companies House and the Home Office register, both public under the Open Government Licence. Matches are exact-name only, so a missing badge never counts against a role.
- Place coordinates come from Ordnance Survey's Open Names (searched through postcodes.io) and the Office for National Statistics list of council districts (`Places/Data/uk-districts.csv`). Both are under the Open Government Licence v3.0. They contain OS data © Crown copyright and database right 2024, and ONS data © Crown copyright. Names the rules can't settle were reviewed by hand once; each decision and its evidence is in `Places/Data/place-corrections.csv`.
- Region and nation outlines for pay by region come from the Office for National Statistics (Regions and Countries, December 2024, ultra generalised; `Places/Data/uk-regions.geojson`), under the Open Government Licence v3.0. They contain OS data © Crown copyright and database right 2024.
- A low score is a prompt to check, not proof that a role is fake. A visa sponsor badge means the employer *can* sponsor, not that it will for that role.

## Licence

MIT
