# Contributing to Role Radar

How the code is organised, and the rules every change follows. New work is reviewed against this page.

## Layers: who may do what

| Project | Holds | May use | Never |
|---|---|---|---|
| `RoleRadar.Core` | Domain rules and calculations: clustering, scoring, salaries, insights, queries | .NET only | I/O, databases, HTTP, clocks (`now` is passed in), UI wording beyond plain labels |
| `RoleRadar.Infrastructure` | Everything with side effects: EF Core, job-board and register clients, background ingestion, Claude | Core | Business rules (call Core), HTML |
| `RoleRadar.Web` | Pages, components, the minimal API and its contracts (`Api/Contracts`), formatting for display | Core, Infrastructure services | Queries on `RoleRadarDbContext`, calculations that aren't display formatting |
| `RoleRadar.Tests` | xUnit tests for all three | everything | Hitting real job boards or registers |

Dependencies point one way: Web → Infrastructure → Core. If Core needs something from outside, it takes it as a parameter (a value, a `Func`, or a dictionary), as `MarketAnalyzer.Analyze` does with company records.

## Separation of concerns: where a new thing goes

- **A rule about the market** (what counts as a repost, a day rate, a live role) goes in Core, once, with a test.
- **A number a page shows** is worked out in Core (`Insights.*`, `OnsBenchmarks.*`, `MarketSnapshot.*`) and the page only renders it. If you're writing LINQ over roles inside a `.razor` file, it belongs in Core.
- **Data a page needs from the database** comes from an Infrastructure service (`SiteStatusService`, `MarketHistoryService`). Pages never inject `RoleRadarDbContext`.
- **Display formatting** (money, dates, percentages, plurals, CSS classes) goes in `UiFormat`.
- **A block of markup used twice** becomes a component in `Components/Shared` (`RoleCard`, `BarRow`, `SalaryTable`, the `*Card` components).

## Don't repeat yourself: use the existing homes

Before writing any of these, use the one that exists:

| Need | Use |
|---|---|
| Day-rate cutoff, salary midpoint, median, percentile, rounding pay | `Pay` |
| A role's comparable pay or advertised midpoint | `Insights.ComparablePay`, `Insights.RoleMidpoint` |
| "Above market": an advertised annual salary (stated period) whose midpoint beats the 90th percentile of live roles in its category and level, else its category, 10 others needed, never itself, never with a scam warning; roles listed in many places are in no group | `AboveMarket.Mark` → `RoleView.AboveMarket`, set by `MarketSnapshot.WithAboveMarket` once the live window is known; chip text `UiFormat.AboveMarketChip`. Not in the API |
| A pay table on Insights: one row per group with roles, quartiles and median, annual salaries and day rates never mixed (by category, day rates by category, seniority, region, working pattern) | `Insights.PayByCategory`, `DayRatesByCategory`, `SalaryBySeniority` (+ `SalariedWithoutLevelShare`), `SalaryByRegion`, `SalaryByWorkMode`, all over the private `Insights.Buckets`; shown by `<SalaryTable>` |
| Whether an advert is for a job abroad (left out of roles, statistics, history and near-me, but kept stored): a location part naming another country or a reviewed overseas place; a name also in the UK only with backing from the title or the same advertiser's same job; a title alone never moves a UK-placed advert | `OverseasAdverts.Split`, applied by `MarketSnapshotService` (logs "Overseas: N adverts left out") and `MarketHistoryService`. Reviewed names in `Places/Data/overseas-places.csv` (name, country, also_uk, evidence), read by `OverseasPlacesData` and versioned on its own: editing it never re-checks place names |
| Which UK region or nation a point is in (England's 9 regions, Wales, Scotland, Northern Ireland) | `UkRegions.Of` over `RegionShape`s, read by `UkRegionsData` from `Places/Data/uk-regions.geojson`, rebuilt with `tools/uk-regions/generate.cs` and versioned on its own: updating it never re-checks the adverts' places |
| Does an advert or role mention a skill | `Skill.IsMentionedIn`, `Skill.IsMentionedBy`, `Skill.AdvertsMentioning` |
| Repost counting | `RoleCluster.RepostCount`, `RoleCluster.CountReposts` |
| Which adverts are one role; one advertiser's copies only within one pay band per role (same period, top midpoint at most 25% above the lowest, checked when two groups join) | `DuplicateClusterer.Cluster`, `ClusterOptions.PayBandWidth` |
| A role's key, and finding a role or an application by an older key | `RoleCluster.KeyOf` / `Holds`, `MarketSnapshot.Find`, `Applications.FindRole` |
| A role one advertiser lists in 10+ places: distinct located places (10 km, no chaining), the label, the −10 penalty, near-me | `PlaceSpread.Count` / `Of`, `RoleView.Spread`, `SignalScorer.ManyPlacesPenalty`, `RoleQuery.DistanceTo`, `UiFormat.Places` |
| The roles map's places: one marker per located point from the page's filtered list, a role in several places at each, remote / unlocated / 10+ place roles left off and counted | `RoleMap.From` → `MapPlace`, `MapLeftOut` (Core); shown by `RoleMapView` with `wwwroot/js/map.js` |
| The map's basemap file: served in byte ranges, Map option hidden with a warning when it's missing; rebuilt with `tools/basemap/build.sh`, published as a GitHub release and fetched on deploy (`map-fetch`, `docs/map-tiles.md`), never in git or the image | `MapTiles` (`RoleRadar:MapFile`), `MapTilesEndpoint`; libraries in `wwwroot/lib` (see its README) |
| List or map on the roles page (`view=map`), kept out of saved searches | `RoleListView` |
| Which job boards' adverts count (configured, however the last poll went) | `JobBoards.Configured`, used by the analysis and the daily history |
| Is a role live, live roles, find a role by key | `MarketSnapshot.IsLive`, `LiveRoles`, `LiveRolesIn`, `Find` |
| The "all categories" key; .NET's key for internal uses only (old adverts, clustering's default, list order). Pages have no default category: no `category` means all of UK tech | `Categories.AllKey`, `Categories.DotNetKey` |
| Reading `?category=` and building any link that carries it (links always state it, #100) | `CategoryLinks.Resolve`, `CategoryLinks.Href`; `RoleQuery.ToParameters` writes `category=all` |
| A saved search with no category (it meant .NET) | `SavedSearches.StateCategory`, on load and import |
| Verdict wording | `verdict.Label()` |
| A score signal and its points | `SignalFlag` (with `Points`); show it with `<ScoreBreakdown>` |
| A check that needs the whole advert's text | Add a reader to `AdvertText`: it runs once when the details are fetched and only its codes are kept |
| Scam signs in an advert (snippet and full text) | `ScamDetector.ForListing`; new text patterns go in `ScamDetector.Rules` |
| An advert's stated annual salary (no day rates, no guesses) | `JobListing.AnnualSalaryRange` |
| Visa sponsorship wording, pay against the Skilled Worker thresholds | `VisaChecks` (`RoleView.Visa`); show it with `<VisaPanel>` |
| Cutting free text to a length (never splits a character) | `SourceText.Fit`; adverts are fitted to their columns in `ListingStore` |
| Whether the site is working (database reachable, new data arriving), beyond being alive | The freshness rule is `DataFreshness` (Core). `SiteHealthService` (Infrastructure) reads the runs and tests the connection. The checks in `Web/Health` only turn the result into a health status and words, served on `/health/details`; `/health` stays liveness-only (see README) |
| One name for a place ("London, UK" and "Islington" are London); whether a name is a county, region or country | `UkPlace.Name`, `UkPlace.IsBroadArea` |
| Where a place is: coordinates for a place name, or why it has none | `MarketSnapshot.PointOf` (and `IsLocated`). Located once per name by `PlaceLocationService` under the rules in `PlaceLocator`. A name it gets wrong is fixed by a row in `Places/Data/place-corrections.csv` with a reason and evidence, never by a special case in code. To undo or change a correction, replace its row (new coordinates, or empty ones for "no place") rather than deleting it: a corrected place outranks any automatic match, so a deleted row leaves its old coordinates stored. Any edit to `uk-districts.csv` or `place-corrections.csv` in `Places/Data`, comments included, changes the data version, so the next poll re-checks every place name (about 300 searches). A town chosen by name while other places share it (`PlaceMatch.NeedsReview`) is still placed, but logged once with the alternatives ("chose the town, but N other places share the name (Village in Dorset; …)") and named in every poll's "Places:" summary ("towns sharing their name to review: …"). To review: check a few adverts for the name; add a correction row confirming the town, or giving the right place, with the reason and evidence. Either takes it off the list |
| Distance between two places | `GeoDistance.Miles` |
| Roles near a visitor: radius, remote and unlocated roles, nearest first, how far each is | `RoleQuery` (`Near`, `Radius`, `IncludeRemote`, `IncludeUnlocated`; `DistanceTo`, `NearestFirst`, `UnlocatedLeftOut`), so the role list, `/api/roles` and `/feed.xml` agree. `RoleDistance` is a straight line to a role's nearest located place, shown "about X miles" (`UiFormat.PlacesFrom` on cards). The page takes the place through `LocationBox`; links carry only the label (`near=CB2`), and a link with a full postcode is redirected to its district's |
| Where a visitor is (a town, city, postcode or postcode district typed in) | `VisitorLocationService.ResolveAsync`, returning a `VisitorLookup` with words for every outcome. A full postcode is cut to its district in `VisitorPlaceInput.Parse` before anything else sees it. Answered locally where it can be (cache, `PostcodeDistricts` for Great Britain, corrections, stored places, council districts); only Northern Ireland districts and names call postcodes.io, under `VisitorCallBudget` (`RoleRadar:VisitorLookupsPerMinute`). Names follow the advert rules (`PlaceLocator`), and where those give up the visitor gets choices (`VisitorPlaces`) labelled "Name, Area", each resolving back to its own place. `Places/Data/gb-postcode-districts.csv` is rebuilt with `tools/postcode-districts/generate.cs` (instructions in the script) and versioned on its own: updating it never re-checks the adverts' places |
| Rebuilding the analysed snapshot after the data changes | `MarketSnapshotService.RefreshAsync`. A poll calls it once, at the end, if any step changed data (`IngestionWorker`). A new polling step reports whether it changed anything instead of rebuilding itself |
| Reading the analysed snapshot, and what happens when it can't be built | `MarketSnapshotService.GetAsync`. `SnapshotWarmUp` builds the first one at startup. Rebuilds that requests start are shared and run until the app stops (a caller's token ends only its own wait). After a failed rebuild, requests don't start another for `RetryFailedAfter` (1 minute): a stale snapshot keeps being served, and with none `GetAsync` throws `SnapshotUnavailableException` at once. Only the worker's `RefreshAsync` bypasses that. `SnapshotUnavailableHandler` (Web) turns that exception into 503 + `Retry-After`: a short answer for `/api` and `/feed.xml`, the error page saying "temporarily unavailable" for pages. Don't add a second cache, retry loop or per-page catch around it |
| A page part that reads the database but can do without it | The service's `Try…` method returning `OptionalRead<T>` (`SiteStatusService.TryGetAsync`, `MarketHistoryService.TryGetAsync`, `RoleEnricher.TryGetCachedAsync`). Only database failures become "unavailable"; the page shows a short note in its place |
| Changing the database model | Add a migration and update the snapshot; `MigrationTests` fails until they match |
| "1 role" / "3 roles" | `UiFormat.Count`, `UiFormat.Plural` |
| Money, money differences, "3 days ago", "2 h 10 min", percentages | `UiFormat.Money`, `MoneyDiff`, `Ago`, `Elapsed`, `Percent` |
| What an advert's pay is per: the board's stated period, else inferred by size (over £2,000 a year, up to £150 an hour, a day between) | `Pay.Of` → `StatedPay` (`PeriodStated`); the only rule, used by annual ranges, the estimator, Insights, visa and contract checks and clustering |
| A role's pay: the range in its main period, whether that period is stated, whether its adverts mix periods | `RoleCluster.Pay` (`Pay.OfRole` → `RolePay`), `DisclosedSalary` |
| A role's stated period, only when every advert in its main period states it | `RoleCluster.SalaryPeriod` |
| The pay figure shown for a role, with its period and basis: advertised, inferred (period read by size) or estimated; the same on cards, the role page, the map, the feed and the API (`basis`, `period`) | `SalaryFigure.Of` (`PayBasis`), shown by `UiFormat.SalaryWithBasis`, `RssFeed`, `SalaryBand.From` |
| The fewest roles a pay statistic may use (every bucket, category and month median, the daily median, estimates, skill premiums and their per-level comparison, ONS comparisons); below it a figure is null and shown "Not enough data (n roles)" | `Pay.MinimumSample` (10), `Pay.Quartiles`, `UiFormat.NotEnoughData` |
| A stated figure implausible for its period (a year under £5,000, a day over £3,000, an hour over £500): shown as stated, left out of statistics and counted in "Pay data:" | `Pay.IsPlausible`, `StatedPay.Plausible`, `RolePay.Plausible` / `AnnualMidpoint` |
| A salary estimate: similar roles, one figure per role | `SalaryEstimator` (pool from `RoleCluster`s) |
| Pay across a set of roles (count and quartiles), annual pay and day rates apart; stored each day for trends | `PaySummary`, `Insights.AnnualPay` / `DayRates`, `MarketDay.Salary*` / `DayRate*` (counts null on rows from before they were measured and on rebuilt `Backfilled` rows, which would be survivor-biased) |
| How live pay is stated (periods, the £2,000 size rule, roles mixing periods, small estimates), logged on each rebuild | `PayQuality.Measure`, logged by `MarketSnapshotService` as "Pay data: …" |
| A card's place and work lines ("Remote" said once), and the list's "Show the other 47 roles" | `UiFormat.PlaceLine`, `PlaceTitle`, `WorkLine`, `ShowMore` |
| A role search as URL parameters, and back (page, `/api/roles`, `/feed.xml`, saved searches) | `RoleQuery.ToParameters` / `ToQueryString`, read back by `RoleQueryLink.Read` (bad values named, not guessed) |
| The roles page's filters ↔ its search and URL; a link's unusable values left out with a notice | `RoleListFilters` (`FromLink`, `ToQuery`), `UiFormat.LeftOutOfLink` |
| A list kept in the visitor's browser (never stored by Role Radar) | `BrowserList<T>` over `js/storage.js`; `AppliedStore` and `SavedSearchStore` build on it |
| A page setting the server must see on first load (the remembered sort): one first-party cookie | `RoleSort` (cookie `roleradar.sort`), written by `BrowserCookie` over `js/cookie.js`, read in `Home` and carried with `[PersistentState]` |
| Saved searches: one per search, the limit, visits and what's new, imports | `SavedSearch` (`Open`, `IsNew`, `VisitGap`), `SavedSearches`; counts per search in `SavedSearchRoles`; default names `UiFormat.DescribeSearch` |
| Moving applications and saved searches between browsers | `AppliedListFile` (optional `searches` section), `<SavedDataTransfer>` |
| A bar in a bar list | `<BarRow>` |
| Share of adverts stating pay (overall, by skill, by advertiser, by week) | `Insights.PayStated`, `PayStatedBySkill`, `PayStatedByAdvertiser`, `PayHiddenByAdvertiser`, `PayStatedByWeek` |
| Writing CSV (quoting, formula-injection guard, Excel BOM) | `Csv.Write` |
| Reading CSV (quoted fields, doubled quotes, line breaks) | `Csv.Read` |
| Giving the visitor a file to download | `FileDownload.SaveAsync` |
| Copying text to the visitor's clipboard | `ClipboardCopy.CopyAsync` |
| Follow-up reminders on applications | `Applications.FollowUp`, `Applications.FollowUpDue` |
| Role filters from a query string (API, RSS) | `RoleFilter` with `[AsParameters]`, then `RoleQuery` |
| Anything the public API returns | A contract in `Web/Api/Contracts` with a `From(...)` mapper; never an entity or Core model as it is. `ApiContractTests` locks the field names |
| An in-memory database in a test | `TestDb` |
| A listing, role cluster or role view in a test | `TestData.Listing`, `TestData.Cluster`, `TestData.Role` |

If the same expression appears a second time, extract it then, into the right layer, and replace the first copy too.

## Single responsibility

- **One main type per file**, named after it. Small records used only by that type may share its file. Big static classes are split into `partial` files by concern (see `Core/Insights/`).
- **A class does one job**: a client talks to one external service, a service runs one workflow, a page lays out one screen.
- **Methods do one thing.** If a method needs a comment to separate its stages, the stages are methods.
- **Options classes** sit next to the one service that reads them.

## Loose coupling

- Every dependency is handed in through the constructor (dependency injection) and registered in `DependencyInjection.cs` or `Program.cs`. No service creates another with `new`.
- Time comes from the injected `TimeProvider`, never `DateTime.Now` or `DateTimeOffset.UtcNow`; Core methods take `now` as a parameter.
- Settings come from options classes bound to configuration, never hard-coded keys or limits.
- Add an interface when there's a second implementation or an external system to stand in for (as with `IJobSource`), not for every class. Tests fake the edges (HTTP handlers, the in-memory database) rather than mocking services.

## Code style

- Comments say **why**, not what. Public members get a `<summary>` when the name alone doesn't explain the rule behind them.
- No magic numbers in logic: name them (`Pay.DayRateCeiling`, `RoleCluster.RepostGap`, `SignalScorer.StaleAfterDays`).
- Dates come from an injected `TimeProvider` (`FixedClock` in tests), never `DateTime.Now`.
- Unknown input is refused with a clear 400, never silently treated as "everything".
- External text (job adverts, register rows) is data: cleaned on the way in (`SourceText`), encoded on the way out.

## Tests

- Every rule in Core has a test, named as a sentence about the behaviour (`Reposts_by_one_advertiser_use_the_same_rule_as_the_role`).
- A bug fix comes with the test that would have caught it.
- CI runs every test, builds the Docker image, waits for its health check and requests every page. All of it must pass before merging.

### Running the whole suite locally (containers)

Windows Smart App Control can block freshly built DLLs, and the PostgreSQL tests skip without a server. Both go away
in Linux containers, which run the same two passes as CI on PostgreSQL 17. You only need Docker Desktop, running:

```
docker compose -f docker-compose.test.yml run --rm tests   # build, tests (SQLite + PostgreSQL tests), tests on PostgreSQL
docker compose -f docker-compose.test.yml down             # stop PostgreSQL; its data is thrown away
```

- The checkout is mounted read-only and copied inside without `bin`, `obj` and `.git`
  (`.devcontainer/test.sh`), so a container run never touches your Windows build or your files.
- `CI=true` is set inside, so a missing PostgreSQL fails the run instead of skipping tests. "All tests passed" and
  exit code 0 mean both passes passed with nothing skipped.
- NuGet packages are cached in the `roleradar-test_nuget` volume, so later runs are quicker.
- **Dev container:** "Reopen in Container" in VS Code (or any dev-container tool) uses `.devcontainer/devcontainer.json`:
  the .NET 11 SDK with PostgreSQL alongside. Run the suite there with `bash .devcontainer/test.sh`.
- Report a change as tested only after this run passes, and give its two "Passed!" lines.

## Workflow

1. Branch from `main`. `main` is protected: every change goes through a pull request.
2. Keep pull requests to one concern. A refactor doesn't change behaviour; if it has to, say so in the PR.
3. CI (`test` and `docker`) must be green. Merge with squash.
4. Deploy to Coolify from `main` by hand after merging, then check the site is healthy.

### Reviewing place names

Every edit to `Places/Data/place-corrections.csv`, comments included, changes the place data version, so the next poll re-checks every place name (about 300 searches). Batch the reviews rather than fixing one town at a time:

1. Let towns build up. Each poll's "Places:" log line names the towns sharing their name that still need review ("towns sharing their name to review: …"), for example Woodbridge and Taunton.
2. Every few weeks, check each listed town: read a few of its adverts to see which place they mean.
3. Add every correction row from that check (confirming the town, or giving the right place, each with its reason and evidence) in **one** pull request, so place names are re-checked once.
