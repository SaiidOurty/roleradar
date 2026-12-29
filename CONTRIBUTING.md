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
- **A number a page shows** is worked out in Core (`Insights.*`, `OnsBenchmarks.*`, `MarketSnapshot.*`) and the page only renders it. If you're writing LINQ over roles inside a `.razor` file, it belongs in Core. The insights page reads its figures from `InsightsReports`, which works them out once per snapshot and category (#140): add a new insights figure there, not in the page.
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
| Whether an advert is a contract, and why, strongest first: a stated IR35 status; a day rate; the title naming contract (the employment term, never "Contracts Manager") or permanent, not both; the board's job type (Reed's contract, permanent or temporary); contract wording in the text without "permanent". Hourly pay is not evidence | `WorkArrangements.Evidence` → `ContractEvidence`, used by `WorkArrangements.Read`; `MarketSnapshotService` logs "Contract terms: …" per rebuild |
| Work mode, office days and seniority from the full advert, when the title and snippet don't say (strict: wording about this role, not passing mentions) | `ArrangementText` (an `AdvertText` reader, codes `mode.*`, `office-days.*`, `level.*`); used by `WorkArrangements.Read` and `RoleCluster.Seniority` |
| Which UK region or nation a point is in (England's 9 regions, Wales, Scotland, Northern Ireland) | `UkRegions.Of` over `RegionShape`s, read by `UkRegionsData` from `Places/Data/uk-regions.geojson`, rebuilt with `tools/uk-regions/generate.cs` and versioned on its own: updating it never re-checks the adverts' places |
| Which skills a role's full adverts ask for (Insights skill shares, premiums and pay by skill, the match, Compare, the skills filter), out of the roles read for skills (round 4, PR 04) | `SkillNeeds.For` (essential and nice to have), `SkillNeeds.IsRead`, `SkillNeeds.Names`; Compare's row from `RoleComparison.SkillsOf` |
| Does an advert's title or snippet mention a skill (the card's short stack, the daily history's `Skills`) | `Skill.IsMentionedIn`, `Skill.IsMentionedBy`, `Skill.AdvertsMentioning` |
| Repost counting | `RoleCluster.RepostCount`, `RoleCluster.CountReposts` |
| Which adverts are one role; one advertiser's copies only within one pay band per role (same period, top midpoint at most 25% above the lowest, checked when two groups join) | `DuplicateClusterer.Cluster`, `ClusterOptions.PayBandWidth` |
| A role's key, and finding a role or an application by an older key | `RoleCluster.KeyOf` / `Holds`, `MarketSnapshot.Find`, `Applications.FindRole` |
| A role one advertiser lists in 10+ places: distinct located places (10 km, no chaining), the label, the −10 penalty, near-me | `PlaceSpread.Count` / `Of`, `RoleView.Spread`, `SignalScorer.ManyPlacesPenalty`, `RoleQuery.DistanceTo`, `UiFormat.Places` |
| The score and verdict: every point for or against a role, and the verdict bands (fix prompt round 2: no named employer −10, one advert text in 6+ places −10, a contract with no rate −10, up to −45 for re-posts, +5 for a licensed visa sponsor; Mixed from 55) | `SignalScorer` (constants at the top; copied places from `PlaceSpread.CopiedPlaces`); short labels in `RoleReasons.Short` |
| The roles map's places: one marker per located point from the page's filtered list, a role in several places at each, remote / unlocated / 10+ place roles left off and counted | `RoleMap.From` → `MapPlace`, `MapLeftOut` (Core); shown by `RoleMapView` with `wwwroot/js/map.js` |
| The map's basemap file: served in byte ranges, Map option hidden with a warning when it's missing; rebuilt with `tools/basemap/build.sh`, published as a GitHub release and fetched on deploy (`map-fetch`, `docs/map-tiles.md`), never in git or the image | `MapTiles` (`RoleRadar:MapFile`), `MapTilesEndpoint`; libraries in `wwwroot/lib` (see its README) |
| List or map on the roles page (`view=map`), kept out of saved searches | `RoleListView` |
| Which job boards' adverts count (configured, however the last poll went) | `JobBoards.Configured`, used by the analysis and the daily history |
| Is a role live, live roles, find a role by key | `MarketSnapshot.IsLive`, `LiveRoles`, `LiveRolesIn`, `Find` |
| The "all categories" key; .NET's key for internal uses only (old adverts, clustering's default, list order). Pages have no default category: no `category` means all of UK tech | `Categories.AllKey`, `Categories.DotNetKey` |
| How many places an API role lists: at most `RoleSummary.ListLocations` (5) on `/api/roles` with `locationCount`, all of them on `/api/roles/{id}`; distances and `near` always use every place | `RoleSummary.From(…, maxLocations)`, called by `ApiEndpoints` |
| Where a role is, in words: "Remote (UK)" for a remote role, else its main advert's place (site, API `location`, RSS); the API's `advertisedLocation` keeps the advert's place | `RoleLocation.Primary` (Core); `UiFormat.Places` adds the many-places and "+N" forms for cards |
| Reading `?category=` and building any link that carries it (links always state it, #100) | `CategoryLinks.Resolve`, `CategoryLinks.Href`; `RoleQuery.ToParameters` writes `category=all` |
| Which category an advert is in, and which adverts aren't software jobs at all (left out); factory and lab quality jobs kept out of QA & testing | `CategoryClassifier.Match`; the QA check is `NonSoftwareQuality.Is` (title and snippet: physical-work wording with no software wording) |
| A saved search with no category (it meant .NET) | `SavedSearches.StateCategory`, on load and import |
| A page's title and head: description (110–160 characters), canonical (public address + path, no query), Open Graph and Twitter card; `noindex` for error and not-found pages (#126) | `<PageMeta>` on every page, never `<PageTitle>`; fixed pages' titles and descriptions in `SitePages`; a role's description from `PageDescription.ForRole` and its title from `TitleText.ForRole`; titles 25–60 characters, brand dropped by `TitleText.WithBrand` when it doesn't fit (#134); the share card `wwwroot/og-image.png` from `tools/og-image/card.html`, and each main page's card in `wwwroot/og/` from `tools/og-image/render-pages.mjs` (`SitePage.Image`); icons from `PingArt.FaceSvg` via `tools/icons/render-icons.mjs`; FAQ questions in `SiteFaq` (shown on /about and emitted as FAQPage) (#138) |
| robots.txt, sitemap.xml (crawlable fixed pages + every live role) and llms.txt; a page that only shows browser-saved data is `Crawl: false` in `SitePages` (#128) | `CrawlFiles` (Core), served by `CrawlEndpoints` |
| JSON-LD (Organization + WebSite on every page; no JobPosting); a nested page's BreadcrumbList (#130) | `StructuredData.SiteScript`, in `App.razor`; trails from `Breadcrumbs` (roles: `ForRole`) passed to `<PageMeta Breadcrumbs=…>` |
| Analytics: Google Analytics 4 with consent, and the CSP origins it needs (#144, #186) | `SiteAnalytics` (settings `Analytics:GoogleMeasurementId` and `Analytics:Domain`), rendered in `App.razor` as the site's own `wwwroot/js/analytics.js`; its `ContentSecurityPolicy` goes to `UseSecurityHeaders` |
| Analytics consent: the cookie banner and the choice on /cookies (#186) | `ConsentBanner` (in `App.razor`, `data-permanent`) and the `data-consent` buttons; `js/analytics.js` loads Google's tag only after Accept and strips query strings |
| Analytics events: the named clicks sent to Google Analytics (#157, #186) | `AnalyticsEvents` constants, set as `data-track="@Analytics.Track(...)"` (left out when analytics is off); any new one is listed on the privacy page |
| The site's address for absolute links (feed, canonicals, share tags) | `SiteAddress.Root` (`RoleRadar:PublicUrl`, else the request's), `SiteAddress.Canonical` |
| Dark theme | Colours are CSS variables in `app.css`: `:root` (light, the default) and `[data-theme="dark"]`. Use the variables, never a raw colour, and `--link` (not `--action`) for text links. The choice is the `roleradar.theme` cookie (`Components/Shared/SiteTheme`), read by `App.razor` so the page arrives in it; `wwwroot/js/theme.js` only handles the header switch. `SiteThemeTests` checks text contrast in both themes |
| Contact form (#188) | Rules (field limits, header safety, the email) in `Core/ContactForm`; sending in `Infrastructure/Contact/SmtpContactMailer` (MailKit, port 465, settings from `SMTP_*` and `CONTACT_*` read per message); the 5-an-hour limit in `Web/Contact/ContactRateLimit`; the form in `Pages/Contact.razor`. The visitor goes in Reply-To, never From (DMARC p=reject). Change the privacy page section with it |
| Trust pages: contact, privacy, cookies, terms, methodology, disclosure (#136) | Static pages at `/contact`, `/privacy`, `/cookies`, `/terms`, `/methodology`, `/disclosure`, entries in `SitePages`, linked from the footer. Update them when what the site stores, sets or loads changes (a new cookie, localStorage key, third-party script or data source). Who runs the site (Scentro, the data controller) and the inbox come from `Core/SiteIdentity` (#190), never typed into a page |
| A blog article: written and published in Polaris CMS at `/studio` (#152); categories and the blog's settings in `polaris/polaris.config.json` | Pages `BlogIndex` (Role Radar's head and intro, then `<PolarisCards>`), `BlogPost` (`<PolarisPost>`) and `BlogCategory` (`<PolarisPostList>`); sitemap and llms.txt get articles from `BlogArticles`; the vendored server and client in `vendor/polaris/`, never edited (see docs/blog.md) |
| A role's pay in words ("£60,000–£70,000/year", "around … (estimated)", "salary not stated") | `SalaryFigure.Text` |
| Verdict wording | `verdict.Label()` |
| A score signal and its points | `SignalFlag` (with `Points`); show it with `<ScoreBreakdown>` |
| A check that needs the whole advert's text | Add a reader to `AdvertText`: it runs once when the details are fetched and only its codes are kept |
| Whether a role is a paid-training scheme (course-fee wording, a known training provider, a trainee title in many places) | `TrainingScheme` (`TrainingScheme.Codes` is an `AdvertText` reader; the flag is added by `SignalScorer`; `RoleView.TrainingScheme`; filter `RoleQuery.IncludeTrainingSchemes`) |
| Whether an advert is closed (Reed's details call has no job, or its closing date has passed), and so whether a role is live | `AdvertClosure.IsClosed` (`JobListing.ClosedAt` set by `AdvertText.Apply`); used by `MarketSnapshot.IsLive` and `MarketHistory.Measure`; quiet adverts re-checked by `AdvertDetailService` |
| Which roles on the list are one advertiser's same advert in other places, folded under the first | `AdvertCopies.Collapse` → `ListEntry` (list display only; roles are not merged), used by `Home.razor` |
| Which advert link a role shows in the API, and one role with all its adverts | `RoleCluster.AdvertUrl`; contracts `RoleSummary.Url` and `RoleDetail`/`AdvertDto` (Web/Api/Contracts), served at `/api/roles/{id}` |
| Showing the match: list chip, sort and filter, role page card | `RoleCard` (`Match`), `Home` (`RoleSort.Match`, match filter), `MatchPanel` on role pages |
| How well a role suits a visitor (match score and its reasons), never mixed with the signal score | `RoleMatching.Of` (Core), parts and weights in `RoleMatching.Weights` |
| The tracker at a glance (counts by stage, follow-ups due) | `TrackerOverviewCard` on /applied, rendering `Applications.Overview` |
| An application's status, dated history and notes; the tracker overview | `Applications` (`StatusOf`, `Move`, `Note`, `Overview`) and `ApplicationStatus` (Core); old lists read as Applied |
| The roles a visitor picked to compare (browser only, at most 4) | `wwwroot/js/compare.js`; the /compare address is the comparison itself |
| Roles side by side, and which differences are marked | `RoleComparison.Of` (rows `CompareRow`, keys from `RoleComparison.Keys`); the /compare page only renders it |
| Pay over time (weekly, annual and day rates apart, shown from 8 weeks) | `PayTrends.ByWeek` (Core/Insights), shown by `PayTrendCard` on Insights |
| The visitor's real address behind Cloudflare's proxy | `Web/CloudflareClientIp` (dated list of Cloudflare ranges; refresh from cloudflare.com/ips-v4 and ips-v6), run right after `UseForwardedHeaders` |
| Where a link to an advert left out of the analysis (abroad, board switched off) leads | `FormerRoles.Map` (built in `MarketSnapshotService`), used by `MarketSnapshot.Find`; `FoundThroughExcludedAdvert` drives the role page note |
| What a visitor is looking for (match profile), cleaned | `MatchProfile` (Core: several `Levels`, `MustHaves`; an old single `Level` is read through `AllLevels`), kept by `ProfileStore` (browser), filled in on /profile |
| How well a role suits a visitor | `RoleMatching` (Core: beyond the radius is a miss and caps at `OutsideAreaCap`; skills only when read from the advert, full marks from `SkillsForFullMarks`; `TitleFit` ignores generic words); `RoleMatch.Rank` is what "Best match first" sorts on |
| A score reason in a few words, and the ones a role card shows | `RoleReasons` (Web: `Short`, `Top`, `Line`) |
| Scam signs in an advert (snippet and full text) | `ScamDetector.ForListing`; new text patterns go in `ScamDetector.Rules` |
| An advert's stated annual salary (no day rates, no guesses) | `JobListing.AnnualSalaryRange` |
| Visa sponsorship wording, pay against the Skilled Worker thresholds | `VisaChecks` (`RoleView.Visa`); show it with `<VisaPanel>` |
| Skills an advert calls essential or nice to have (headings, cues like "would be a bonus") | `SkillNeeds` (stored on `JobListing.SkillNeeds`, a role's via `SkillNeeds.For`); the line layout comes from `SourceText.Lines` |
| Whether an advert is closed (details call, page gone from Reed, closing date) | `AdvertClosure` (Core: `IsClosed`, `FromStatus`, `Record`); the daily page check is `AdvertPageCheckService` with `AdvertPageChecker` (HEAD to reed.co.uk job pages only, one every 1-2 s with jitter, Retry-After honoured; riskiest first by `AdvertPageCheckService.Order`; `Reed:MaxPageChecksPerRun`, `Reed:RecheckPagesAfterHours`; each run a `StepRun`, today's totals on /status via `SiteStatusService.PagesToday`) |
| Hard requirements in an advert (SC/DV/NPPV/BPSS, sole UK nationals, driving licence, shifts, on-call) | `HardRequirements` (Core; hedged sentences are skipped), a role's via `RoleCluster.Requirements`; badges in `RoleCard`, the role page's `RequirementsPanel`, the filter is `RoleQuery.IncludeClearance` (`clearance=false`) |
| Where a role's work mode, seniority and skills came from (listing, full advert, unknown) | `RoleFactSources` (Core), served as `sources` on the API; the listing-only work mode is `WorkArrangements.ListingMode` |
| Whether two adverts are copies of one advert (other town, pay, title or agency) | `AdvertFingerprint` (Core: what is left out before comparing, `Of`, `Similarity`), stored on `JobListing.Fingerprint` by `AdvertText.Apply`; the merge rule and its 14-day window are in `DuplicateClusterer` (`ClusterOptions.FingerprintThreshold`, `CopyWindow`) |
| The title search (all words, exact phrase first, some-words fallback) | `TitleSearch` (Core), used by `RoleQuery.Apply`, `RoleQuery.ApplyOrSomeWords` and `RoleQuery.PhraseFirst`. Never `Text.TitleTokens`, which merges synonyms for grouping copies |
| What kind of advertiser posted a job (agency, employer, job board, training provider / unclear) and the high-volume flag | `AdvertiserTypes` (Core: `KnownJobBoards`, `IsHighVolume`, `Of`), carried on `AdvertiserReport.Kind` / `HighVolume`; per advertiser on a role page via `MarketSnapshot.AdvertiserFor`. Trading names on the register: `CompanyChecks.TradingNameOf` (one active company only); unmatched names rechecked after `CompaniesHouse:RecheckUnmatchedAfterDays` |
| The one skills list, grouped by area (profile picker, Insights area totals) | Skills are defined once in `Categories` (shared fields such as `CSharp`, `JavaScript`, `Ai`; never a second name for the same skill); areas in `SkillAreas` (Core); totals by `Insights.SkillAreaTotals`. Security clearance is a hard requirement (`HardRequirements`), not a skill |
| A trailing place in a job title (".NET Developer - Colchester"); a county read as its county town ("Leicestershire" is Leicester) | `UkPlace.TitleWithoutPlace`, `UkPlace.CountyAsTown`; used by `AdvertCopies` (14-day window) and the clusterer's titles and `SameLocation`; Insights categories and advertiser `Jobs` count `AdvertCopies` groups |
| A page per job type (/jobs/{type}), town (/jobs/in/{town}) or type in a town (/jobs/{type}/in/{town}): title, description, facts, and whether search engines are offered it (10+ roles, settled over 14 days; towns start out) | `JobPages` and `JobPageFacts` (Core), shown by `JobPageBody`; towns are `JobTownMap` (ONS districts, London as one; a role counts in the town of its nearest district) with daily counts in `TownDay` and `TypeTownDay`, recorded by `TownHistoryService` after each rebuild; `JobTypeIndex` and `JobTownIndex` (Web/Seo) read the stored rows; the sitemap lists only indexed ones; the roles page with that category gives the type page as its canonical |
| Which live adverts are read in full each poll (unread share, backfill, retries) and how far reading has got | `AdvertDetailService` (`Split`, `RetryPause`; `Reed:UnreadSharePercent`, `Reed:MaxBackfillPerRun`, `Reed:DetailsRetryPauseSeconds`); each run is a `StepRun`, shown on /status through `SiteStatusService` (`ReadInFull`, `LastDetailsRun`) |
| Reading a CV (/cv): text runs into lines, sections and warnings; a date range wrapped onto the next line joined back into one line (`CvDates.WrapsOnto`); under Experience, a bold line with a date or bullet within `CvText.JobTitleLookahead` lines below is a job title, not a heading | `CvText` in Core/CvReview (one type per file: `CvFile`, `CvReading`, `CvSection`, `CvWarning`). The browser reads the file with `js/cv.js` (pdf.js, mammoth.js in wwwroot/lib) and sends only text through `CvReader`; nothing stores or logs it |
| A CV check (what it found, why, source) | `CvCheck` from `CvConventions` (readable + UK conventions) in Core/CvReview; sources in `CvSource`, each claim matching what its page says; dates via `CvDates` (job dates only; the latest job, order and "since your last job" note use `CvDates.Recency`: ongoing first, then end date, then start date; `CvJob.Latest` for the job with the most detail and the skills match) |
| Evidence checks on CV job bullets, and their made-up before/after examples | `CvEvidence` and `CvRewrite.Library` in Core/CvReview (rules only, never AI) |
| The CV market match (benchmark skills for a target, a CV scored against them) | `CvMarket` in Core/CvReview; the Web side is `CvBenchmarks` (shared by /cv and /api/cv-benchmark, never sees a CV) |
| CV grades, top fixes and the downloadable report | `CvGrading` (weights, letters) and `CvReport` in Core/CvReview; roles that fit via `CvBenchmarks.BestFitAsync` (the F6 `RoleMatching`); target and last grade only in `CvStore` (localStorage) |
| The optional AI rewrite of CV bullets | `CvBulletRewriter` in Infrastructure/Ai (consent first, off without a key, limits held in memory, nothing stored); personal details out with `CvRedaction`, new facts dropped by `CvRewriteGuard` (Core/CvReview) |
| Listing a CV rule for /methodology#cv | `CvRules.All` in Core/CvReview (a test keeps it in step with the checks); calibration against recruiters in tools/cv-calibration |
| Cutting free text to a length (never splits a character) | `SourceText.Fit`; adverts are fitted to their columns in `ListingStore` |
| Whether the site is working (database reachable, new data arriving), beyond being alive | The freshness rule is `DataFreshness` (Core). `SiteHealthService` (Infrastructure) reads the runs and tests the connection. The checks in `Web/Health` only turn the result into a health status and words, served on `/health/details`; `/health` only waits for the warm-up (`StartupReadiness`, docs/deploys.md) |
| One name for a place ("London, UK" and "Islington" are London); whether a name is a county, region or country | `UkPlace.Name`, `UkPlace.IsBroadArea` |
| Where a place is: coordinates for a place name, or why it has none | `MarketSnapshot.PointOf` (and `IsLocated`). Located once per name by `PlaceLocationService` under the rules in `PlaceLocator`. A name it gets wrong is fixed by a row in `Places/Data/place-corrections.csv` with a reason and evidence, never by a special case in code. To undo or change a correction, replace its row (new coordinates, or empty ones for "no place") rather than deleting it: a corrected place outranks any automatic match, so a deleted row leaves its old coordinates stored. Any edit to `uk-districts.csv` or `place-corrections.csv` in `Places/Data`, comments included, changes the data version, so the next poll re-checks every place name (about 300 searches). A town chosen by name while other places share it (`PlaceMatch.NeedsReview`) is still placed, but logged once with the alternatives ("chose the town, but N other places share the name (Village in Dorset; …)") and named in every poll's "Places:" summary ("towns sharing their name to review: …"). To review: check a few adverts for the name; add a correction row confirming the town, or giving the right place, with the reason and evidence. Either takes it off the list |
| Distance between two places | `GeoDistance.Miles` |
| Roles near a visitor: radius, remote and unlocated roles, nearest first, how far each is | `RoleQuery` (`Near`, `Radius`, `IncludeRemote`, `IncludeUnlocated`; `DistanceTo`, `NearestFirst`, `UnlocatedLeftOut`), so the role list, `/api/roles` and `/feed.xml` agree. `RoleDistance` is a straight line to a role's nearest located place, shown "about X miles" (`UiFormat.PlacesFrom` on cards). The page takes the place through `LocationBox`; links carry only the label (`near=CB2`), and a link with a full postcode is redirected to its district's |
| Where a visitor is (a town, city, postcode or postcode district typed in) | `VisitorLocationService.ResolveAsync`, returning a `VisitorLookup` with words for every outcome. A full postcode is cut to its district in `VisitorPlaceInput.Parse` before anything else sees it. Answered locally where it can be (cache, `PostcodeDistricts` for Great Britain, corrections, stored places, council districts); only Northern Ireland districts and names call postcodes.io, under `VisitorCallBudget` (`RoleRadar:VisitorLookupsPerMinute` shared, `RoleRadar:VisitorLookupsPerVisitorPerMinute` per visitor, keyed by `VisitorKey`: the client address from `Web/Places/VisitorKeys`, or one per circuit). postcodes.io "not found" answers are remembered for 10 minutes (`VisitorLookupCache.TryGetMissing`). Names follow the advert rules (`PlaceLocator`), and where those give up the visitor gets choices (`VisitorPlaces`) labelled "Name, Area", each resolving back to its own place. `Places/Data/gb-postcode-districts.csv` is rebuilt with `tools/postcode-districts/generate.cs` (instructions in the script) and versioned on its own: updating it never re-checks the adverts' places |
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
4. Deploy to Coolify from `main` by hand after merging, then check the site is healthy. Two copies run side by side during a deploy (docs/deploys.md): only one polls at a time (`IngestionLock`), and a migration must leave the old copy working.

### Reviewing place names

Every edit to `Places/Data/place-corrections.csv`, comments included, changes the place data version, so the next poll re-checks every place name (about 300 searches). Batch the reviews rather than fixing one town at a time:

1. Let towns build up. Each poll's "Places:" log line names the towns sharing their name that still need review ("towns sharing their name to review: …"), for example Woodbridge and Taunton.
2. Every few weeks, check each listed town: read a few of its adverts to see which place they mean.
3. Add every correction row from that check (confirming the town, or giving the right place, each with its reason and evidence) in **one** pull request, so place names are re-checked once.

## Running the app locally

With no API keys, the app runs on a clearly labelled synthetic dataset that uses fictional companies.

```bash
dotnet run --project src/RoleRadar.Web        # http://localhost:5167, SQLite, demo data
dotnet test
```

The local SQLite file (`src/RoleRadar.Web/roleradar.db`) is created once and never gets tables added later, because only PostgreSQL uses migrations. After pulling a change that adds a table (for example F1.1's `place_locations`), delete that file and let the app recreate it. It only holds local data. If you skip this, the analysis fails with a "no such table" error.

With PostgreSQL and live data:

```bash
cp .env.example .env    # add a Reed key, optionally Companies House and Anthropic keys
docker compose up --build   # http://localhost:8080
```

| Setting | Env var | Notes |
|---|---|---|
| Reed key | `Reed__ApiKey` | Free at reed.co.uk/developers |
| Adzuna keys | `Adzuna__AppId`, `Adzuna__AppKey` | Optional; the client exists but production doesn't use it |
| Companies House key | `CompaniesHouse__ApiKey` | Optional, free at developer.company-information.service.gov.uk; turns on advertiser checks |
| Claude key | `Claude__ApiKey` | Optional, powers "What is this job really?": the card shows only with this set and a stored explanation for the role |
| Database | `ConnectionStrings__RoleRadar` | `Host=...` uses PostgreSQL, anything else uses SQLite |

The visa sponsor register needs no key: it is read from GOV.UK whenever live data is being fetched.

## Deploying (Coolify)

Create a **Dockerfile** application from this repo for the web app, with the settings in `docs/deploys.md` (`deploy/roleradar-web.env` and `deploy/roleradar-web.labels`), and a **Docker Compose** resource using `docker-compose.coolify.yml` for the blog's CMS and the map download. The web app on its own gets Coolify's rolling updates, so deploys don't take the site down.

- Production deploys by hand from `main` once CI is green, and takes a database backup first.
- The public address is https://roleradar.uk (`RoleRadar__PublicUrl`, set on the `roleradar-web` app). Other addresses listed in `RoleRadar__RedirectHosts` (the old sslip address and `www.roleradar.uk`) get a permanent redirect to it, done by `LegacyHostRedirect` (#122, #124); keep them on the Coolify service so they still have a certificate.
- The roles map's basemap file is not in the image; how it is served and replaced is in [docs/map-tiles.md](docs/map-tiles.md).

### Health endpoints

| Endpoint | Answers | Use it for |
|---|---|---|
| `/health` | Has this copy warmed up, and is it alive? 503 until the analysis has been built once, then always 200 `Healthy`: it checks nothing outside the app | Docker's HEALTHCHECK, which Coolify and Traefik rely on: a deploy sends traffic to the new copy only once it's ready (docs/deploys.md). Never make it stricter after start-up: Traefik stops routing to an unhealthy container, so a job board outage would take the whole site offline |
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
