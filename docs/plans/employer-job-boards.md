# Plan: adverts straight from employers' job boards

Status: Greenhouse built (round 4, PR 16): 20 hand-checked boards in `Sources/Data/employer-boards.csv`, switched on with `EmployerBoards__Enabled=true`. Lever, Ashby and SmartRecruiters are not built; each needs the owner's approval first.

## Why

Every role on Role Radar comes from Reed today. Many UK tech employers publish their openings on a hosted applicant
tracking system (ATS) with a public, unauthenticated job board feed. Reading those would add adverts **from the employer
itself**: no agency in between, the real employer named, and often the full text and pay.

## The four systems and their public feeds

To verify before building: each feed's current shape, and its terms of use for republishing listings. Don't rely on the
URLs below without checking them.

| System | Public feed (per company) | Notes |
|---|---|---|
| Greenhouse | `https://boards-api.greenhouse.io/v1/boards/{board}/jobs?content=true` | Board token per company |
| Lever | `https://api.lever.co/v0/postings/{company}?mode=json` | Company slug |
| Ashby | `https://api.ashbyhq.com/posting-api/job-board/{name}?includeCompensation=true` | Often has pay |
| SmartRecruiters | `https://api.smartrecruiters.com/v1/companies/{company}/postings` | Paged |

## How it would fit

1. **A list of employers, kept by hand.** One row per employer: name, system, board id, and the Companies House number when
   known. No crawling to discover boards. Start with 20–50 UK tech employers that already appear on Reed.
2. **One `IJobSource` per system**, in Infrastructure/Sources, like `ReedJobSource`. Each maps a posting to a `JobListing`
   with `Source` set to the system and `PosterType.DirectEmployer`. UK locations only (a posting with no UK place is skipped).
3. **Grouping does the rest.** The existing clustering merges an employer's own posting with the agency copies on Reed,
   so a role gains "advertised by the employer" without new rules.
4. **Labelling.** Each advert links back to the employer's own page, and the source is named on the role page.
5. **Limits.** One request per board per run, at most a few hundred boards, and runs spread over the day.

## Not in this plan

- **Adzuna.** It was reviewed and turned down earlier, because its call limits and terms weren't worth it. It stays out
  unless the owner decides otherwise (see PR 13).
- Scraping career pages that have no feed.
