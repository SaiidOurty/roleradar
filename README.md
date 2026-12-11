# Role Radar

**One real role, not six adverts.** Role Radar tracks UK tech job adverts over time, across 17 categories from .NET, Java and Python to data, AI, cyber security, DevOps, mobile and CRM platforms. It groups the same role advertised by several agencies, spots adverts re-posted to look new, estimates hidden salaries from similar adverts, and gives every role a transparent 0–100 signal score.

![Dashboard](docs/dashboard.jpg)

## Why

Job hunting in UK tech means seeing the same vacancy again and again. Three agencies rewrite one bank's advert, a "new" posting has been up for twelve weeks, and the salary is "competitive". Job boards don't show advert history. Role Radar builds that history itself.

| Same role, 4 advertisers | Re-posted "ghost" job |
|---|---|
| ![Multi-agency role](docs/role-multi-agency.jpg) | ![Ghost job](docs/role-ghost-job.jpg) |

## Features

- **Categories.** Each advert goes into one of 17 categories (`src/RoleRadar.Core/Categories.cs`): a job family in the title decides first (security, AI, data, cloud, QA, mobile), then a language or platform, then the stack in the advert text, then a language search that found it; anything still unclear is general software. Role pages show which rule decided and the stack the adverts mention. Roles are grouped, scored and priced within their category.
- **Visa sponsor badge**: employers on the Home Office register of licensed Skilled Worker sponsors are marked, with a "Visa sponsors only" filter, a `sponsor=true` API/RSS parameter and a share per category on Insights. Agencies, job boards and recruiters never count.
- **Companies House checks.** Advertisers are matched by exact registered name and re-checked monthly. Failing or brand-new companies lower a role's score; long-established direct employers raise it; an "employer" registered as a recruitment business is flagged.
- **Duplicate detection.** Titles are normalised ("Snr C# Engineer" ≈ "Senior .NET Developer") and compared with Jaccard similarity. Advert text is compared with word 3-gram shingles. Matches are merged with union-find, and junior and senior roles are never merged.
- **Agency-aware grouping.** Agencies post many different jobs under one generic title and template. Same-advertiser adverts only merge when the text is a near-identical copy, and each advertiser's repeated boilerplate is ignored when comparing against others.
- **Repost detection.** The same advert published again by the same advertiser 7+ days later counts as a repost. Same-day copies in other towns are flagged as one job listed in several locations.
- **Relevance and places.** Off-topic search results (recruiters, CAD technicians, Python/Java roles) are filtered out, and Reed's postcodes are turned into towns with [postcodes.io](https://postcodes.io).
- **Salary estimation.** A hidden salary is estimated as the p25–p75 range of comparable disclosed salaries. Each advertiser counts once, and day rates and job-board guesses are excluded.
- **Signal score.** Each role starts at 75. Every adjustment, such as direct employer, agency-only, multi-agency, reposts, age, hidden salary or scam patterns, is shown with its reason.
- **Scam checks.** Rule-based detection of WhatsApp-only contact, upfront fees, crypto pay, personal email addresses and pressure tactics.
- **Check an advert.** Paste any advert, including from LinkedIn or Indeed, to run the scam checks and find the same role among the tracked adverts.
- **Role timeline.** Each role shows its history: first advert, each further advertiser, reposts and when it was last seen.
- **Advertiser report cards.** Per recruiter or employer: adverts, roles, re-post rate, how often other advertisers chase the same role, and how often the salary is hidden.
- **Market insights.** Skills in demand across live roles, pay by seniority and town (quartiles), and median advertised pay by month, counted per role rather than per advert.
- **AI explanation (optional).** Claude reads a role's adverts and returns structured JSON with the likely employer behind agency adverts, sector, real stack and what to check. Advert text is treated as untrusted input, results are cached per role, and daily and hourly caps limit spend.
- **JSON API and RSS.** `GET /api/stats`, `GET /api/roles?minScore=70&q=blazor` and `GET /feed.xml?q=blazor`, described at `/openapi/v1.json` and `/api-docs`. Rate limited and cached.
- **Status page.** `/status` shows connected sources, recent fetches and how fresh the analysis is.

## Security and performance

- Strict Content-Security-Policy and other hardening headers, HSTS, per-IP API rate limiting, only `http(s)` links accepted from job boards, input limits, and data-protection keys stored in the database.
- EF Core migrations, with automatic baselining of a database created before migrations existed.
- The analysis is served from memory and rebuilt in the background after each fetch, so pages never wait for it. Pairwise similarity runs on sorted integer token ids: 3,000 adverts are analysed in under a second.
- Dependabot and a vulnerable-package check in CI.

## Stack

| Layer | Tech |
|---|---|
| UI | Blazor Web App (.NET 11, interactive server rendering), hand-written CSS |
| Domain | `RoleRadar.Core`: pure C# with no dependencies; clustering, scoring and salary estimation |
| Data | EF Core 11, PostgreSQL in production, SQLite locally and in tests |
| Ingestion | `BackgroundService` + `PeriodicTimer`, typed `HttpClient`s for the Reed and Adzuna APIs |
| AI | Official Anthropic C# SDK, structured outputs (JSON schema), server-side refusal fallback |
| Ops | Docker multi-stage build, docker compose with Postgres, GitHub Actions CI, `/health` endpoint |

```
src/
  RoleRadar.Core/            domain logic, no I/O
  RoleRadar.Infrastructure/  EF Core, job-board clients, ingestion worker, Claude enricher, demo data
  RoleRadar.Web/             Blazor UI + minimal API
tests/
  RoleRadar.Tests/           xUnit: 108 tests (algorithms, API parsing, SQLite upsert, prompt building)
```

## Run it

With no API keys, the app runs on a clearly labelled synthetic dataset that uses fictional companies.

```bash
dotnet run --project src/RoleRadar.Web        # http://localhost:5167, SQLite, demo data
dotnet test
```

With PostgreSQL and live data:

```bash
cp .env.example .env    # add Reed and/or Adzuna keys, optionally ANTHROPIC_API_KEY
docker compose up --build   # http://localhost:8080
```

| Setting | Env var | Notes |
|---|---|---|
| Reed key | `Reed__ApiKey` | Free at reed.co.uk/developers |
| Adzuna keys | `Adzuna__AppId`, `Adzuna__AppKey` | Free at developer.adzuna.com |
| Companies House key | `CompaniesHouse__ApiKey` | Optional, free at developer.company-information.service.gov.uk; turns on advertiser checks |
| Claude key | `Claude__ApiKey` | Optional, powers "Explain this role" |
| Database | `ConnectionStrings__RoleRadar` | `Host=...` uses PostgreSQL, anything else uses SQLite |

## Deploy (Coolify)

Create a **Docker Compose** resource from this repo. Coolify builds the `web` service, generates `SERVICE_PASSWORD_POSTGRES` for the database, and routes your domain to port 8080. Set the API keys as environment variables. Health check: `/health`.

## Data and ethics

- Data comes from the official Reed and Adzuna APIs. LinkedIn and Indeed are **not** scraped.
- Only short snippets are stored, and every advert links back to its source.
- A low score is a prompt to check, not proof that a role is fake.

## Licence

MIT
