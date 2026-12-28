# Role Radar

**One real role, not six adverts.** Role Radar tracks UK tech job adverts over time. It folds the copies that several agencies post into the one job behind them, scores how real each role looks, and shows what it pays.

**Live:** https://roleradar.uk · Adverts come from the Reed API, refreshed every few hours, across 17 categories from .NET and Java to data, AI and cyber security.

![.NET roles within 25 miles of Manchester, nearest first, each with its score](docs/roles-near.png)

## Why

The same UK tech vacancy is often advertised by several agencies, re-posted to look new, and listed with a "competitive" salary. Job boards don't show an advert's history. Role Radar keeps that history itself and checks each advertiser against public registers.

## What it does

| Feature | How it works |
|---|---|
| **Duplicate detection** | Titles are normalised ("Snr C# Engineer" ≈ "Senior .NET Developer") and compared with Jaccard similarity; advert text with word 3-gram shingles. Matches are joined with union-find. Junior and senior roles never merge, and one advertiser's copies merge only within one pay band. |
| **Trust score** | Every role starts at 75. Each adjustment is shown with its reason: agency-only, several agencies, re-posts, age, hidden salary, Companies House status and scam patterns. The score maps to a verdict: likely real, mixed signals or treat with caution. |
| **Repost detection** | The same advert from the same advertiser 7 or more days later counts as a re-post. Same-day copies in other towns count as one job listed in several places. |
| **Location search and map** | Search near a town or postcode district within a radius in miles, nearest first. The map clusters roles by town and draws a UK basemap the site serves itself, so no map service sees visitors. Places are named one way ("City of London", "Farringdon" and "Islington" are all London). |
| **Saved searches** | Save any filter set, get its RSS feed, and export or import the list. Saved searches and the applied-jobs tracker are kept in the browser's local storage, so there are no accounts and nothing about visitors is stored on the server. |
| **Salary analysis** | Every figure is labelled advertised, inferred or estimated. A hidden salary is estimated as the p25–p75 range of comparable advertised salaries, with each advertiser counted once. Insights shows pay by category, seniority, region and working pattern, with day rates in their own table. Groups under 10 roles show "Not enough data". |
| **Pay benchmarks** | Advertised pay is compared with ONS earnings by occupation. A role is badged "Above market" when its advertised salary beats 9 in 10 similar live roles. |
| **Advertiser checks** | Advertisers are matched to Companies House (status, age, recruitment businesses posing as employers) and to the Home Office register of visa sponsors. Only employers advertising directly can earn the sponsor badge. |
| **Market insights** | Skills in demand, skill pay premiums, working patterns, advertiser report cards and a re-posting leaderboard, all counted per role, not per advert. A daily history row per category records the market over time. |
| **API and RSS** | `GET /api/roles`, `/api/stats`, `/api/history`, `/api/categories` and `/feed.xml`, with the same filters as the site, an OpenAPI document and per-IP rate limits. |

Adverts for jobs abroad are kept but left out of the analysis. The optional "What is this job really?" panel (Claude, structured JSON output) needs an API key and is off on the live site.

| A role and its signals | The map |
|---|---|
| ![Role page: score 30, treat with caution, with each deduction and the salary against ONS earnings](docs/role-signals.png) | ![Map of live UK tech roles clustered by town](docs/map.png) |

| Insights: pay by category | Insights: pay by region |
|---|---|
| ![Pay by category: roles, lower quarter, median and upper quarter, with "Not enough data" under 10 roles](docs/insights-pay-by-category.png) | ![Pay by region: England's regions, the other UK nations and remote](docs/insights-pay-by-region.png) |

## Architecture

```
RoleRadar.Web             Blazor pages and components, minimal API, display formatting
   │
RoleRadar.Infrastructure  EF Core, job-board and register clients, background ingestion, reference data
   │
RoleRadar.Core            the domain: clustering, scoring, pay, places, insights (pure C#, no packages)
```

Dependencies point one way, Web → Infrastructure → Core. **Core is a functional core:** it has no package references and does no I/O, and the clock is passed in as a value. A snapshot of the market is a function of the stored adverts and a time, so every rule is tested with plain values and no mocks. Infrastructure is the imperative shell around it: it fetches, stores, calls Core and keeps the result. The rules for where new code goes are in [CONTRIBUTING.md](CONTRIBUTING.md).

| Pattern | Where | Why |
|---|---|---|
| Functional core, imperative shell | `RoleRadar.Core` vs `Infrastructure` | Domain rules are deterministic and quick to test; side effects stay at the edges. |
| Union-find | `DuplicateClusterer` | If A matches B and B matches C, all three end up in one role, in near-linear time. Each join is checked against the whole role it would create: one advertiser's adverts must stay within one pay band. An advert with no usable place never counts as "the same place" in a title-and-place match, so a chain of matches can't pull unrelated adverts together. |
| Immutable snapshot, served stale while it rebuilds | `MarketSnapshotService`, `MarketSnapshot` | Pages read a finished analysis from memory and never wait for a rebuild. Concurrent callers share one rebuild, and a failure backs off instead of retrying on every request. |
| Strategy | `IJobSource` (Reed, Adzuna) | A job board can be added or switched off without touching ingestion. |
| Typed `HttpClient` + delegating handler | `RetryHandler`, one client per API | Timeouts and retries live in one place per external service. |
| Options with validation on start | `AddValidatedOptions` (`RoleRadarOptions`, `ReedOptions`, …) | Bad configuration stops the app at startup, not halfway through a fetch. |
| Hosted background service | `IngestionWorker` (`BackgroundService` + `PeriodicTimer`) | Fetching runs on a schedule inside the app, with no external cron. |
| Versioned reference data | `PlaceReferenceData.Version` (hash of the embedded CSVs) | Stored place names are re-checked only when the rules or the reviewed data change. Region outlines and overseas places have versions of their own. |
| Records for domain values | `RoleView`, `SalaryFigure`, `AboveMarket`, `OverseasPlace`, … | Value equality and immutability make snapshots safe to share between requests. |
| Output caching and rate limiting | the public API (both), the map file (rate limit) | Repeated reads are cheap, and no one visitor can exhaust the server. |

**Stack:** .NET 11, Blazor Web App (static SSR plus interactive server pages), EF Core 11 (PostgreSQL 17 in production, SQLite locally), Leaflet with protomaps-leaflet reading a PMTiles file in byte ranges, xUnit, Docker, GitHub Actions and Coolify.

## Engineering

- **Tests:** about 1,100 xUnit tests: 1,130 cases on SQLite, then 1,118 again with every database-backed test on PostgreSQL 17. The PostgreSQL schema is built by the real migrations. No test calls a real job board or register.
- **Dev container:** `docker-compose.test.yml` and `.devcontainer/` run the whole suite, PostgreSQL included, on any machine with Docker (see [CONTRIBUTING](CONTRIBUTING.md#running-the-whole-suite-locally-containers)).
- **CI:** every push builds in Release, fails on known-vulnerable packages, runs both test passes, then builds the Docker image and smoke-tests it against PostgreSQL. Dependabot keeps packages current.
- **Migrations:** EF Core migrations, applied at startup on PostgreSQL. A database created before migrations existed is baselined automatically.
- **Deploys:** by hand from `main` once CI is green, with a database backup taken first. `/health` answers 200 once the app has warmed up, so a deploy only sends visitors to a ready copy (see `docs/deploys.md`); `/health/details` reports database reachability and data freshness for monitoring.
- **Process:** every merged change since #26 has had an issue, a branch and a reviewed PR that closes it, with a summary, testing notes and risks. That is 39 PRs so far. `main` is protected.
- **Hardening:** strict Content-Security-Policy and HSTS, only `http(s)` links accepted from job boards, input limits, and data-protection keys stored in the database. Job-board text is treated as untrusted input.

## Data sources and licences

| Data | Source | Licence |
|---|---|---|
| Job adverts | [Reed API](https://www.reed.co.uk/developers) | Reed's API terms. Only short snippets are stored, and every advert links back to Reed. LinkedIn and Indeed are not scraped. |
| Company status | Companies House API | Open Government Licence v3.0 |
| Visa sponsors | Home Office register of licensed sponsors (GOV.UK) | Open Government Licence v3.0 |
| Earnings benchmarks | ONS Annual Survey of Hours and Earnings | Open Government Licence v3.0 |
| Place coordinates | Ordnance Survey Open Names, searched through [postcodes.io](https://postcodes.io); ONS council districts | Open Government Licence v3.0. Contains OS data © Crown copyright and database right 2024; ONS data © Crown copyright. |
| Postcode districts | OS Code-Point Open (Great Britain). Northern Ireland (BT) districts are looked up through [postcodes.io](https://postcodes.io); only the district is sent, never a full postcode. | Open Government Licence v3.0. Contains OS data © Crown copyright and database right; Contains Royal Mail data © Royal Mail copyright and database right; Contains National Statistics data © Crown copyright and database right. |
| Regions and nations | ONS Regions and Countries (December 2024, ultra generalised) | Open Government Licence v3.0. Contains OS data © Crown copyright and database right 2024. |
| Basemap | [Protomaps](https://protomaps.com) daily build, UK extract | © [OpenStreetMap](https://www.openstreetmap.org/copyright) contributors, Open Database Licence |

Place names the rules can't settle were reviewed by hand, and each decision is recorded with its evidence in `Places/Data/*.csv`. Matches against registers use exact names only, so a missing badge never counts against a role. A low score is a prompt to check, not proof that a role is fake.

## Run it

```bash
dotnet run --project src/RoleRadar.Web   # http://localhost:5167: SQLite and a labelled demo dataset, no keys needed
dotnet test
```

Live data, PostgreSQL, settings and deployment: see [CONTRIBUTING.md](CONTRIBUTING.md#running-the-app-locally).

## Licence

MIT
