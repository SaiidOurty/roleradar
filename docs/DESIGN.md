# Role Radar design

**"Scanning the job boards with Ping, so you only chase real roles."** A job hunter should feel they have
a calm, sharp friend checking adverts for them, not another noisy job board.
References studied (10 Dec 2026): citizenly.co.uk (live UI card in the hero with the character perched on it,
one coloured phrase in the headline, one idea per band), yolkday.com (big character on a halo, soft wave seam),
Headspace (flat calm grounds, one strong pill).
Light only. Brand name is always two words: **Role Radar** (code identifiers stay `RoleRadar`).
Footer keeps the owner's portfolio credit (personal project, not a Scentro site).

## World
- **Ground:** `#f3f9fb` (pale ice). Cards white.
- **Ink:** `#22214a` text, `#4a4970` secondary, `#6e6d91` tertiary. Never black.
- **Action:** `#5b32d6` violet (a nod to .NET) pill buttons with white text (contrast 7.4:1). White pills for the alternative.
- **Tints (own whole bands):** lagoon `#dbf2f4`, lilac `#ebe5ff`, butter `#fff3c9`, mint `#dcf5e8`, peach `#ffe7dc`.
- **Semantic:** likely real `#127a5a` on mint, mixed `#8a5a00` on butter, caution `#b8402c` on peach, highlight sunny `#ffc83d`.
- **Type:** Onest only (self-hosted WOFF2, SIL OFL), fallback system sans until the files are added. Headings 800-900, tracking -0.03em. UI 700. Body 450-500.
- **Shape:** radius 12 / 20 / 32, pills for buttons, chips and score badges. Shadows `--lift`, `--lift-2` tinted with the ink.
- **Icons:** inline SVG, 2 px rounded stroke, 24 px grid.

## Ping, the one character
- A round teal radar creature: one orb body, a short antenna with a sunny "blip" at the tip, a pale belly with faint range rings. Fits the product: it scans adverts and pings when something is off.
- File: `src/RoleRadar.Web/Components/Shared/PingArt.cs` (SVG strings) and `Ping.razor` (wrapper).
  Poses: `happy`, `wave`, `scan`, `think`, `read`, `cheer`, `oops`, `sleep`. Face = logo mark and favicon.
- Where: home hero (`scan`, on a halo, "Hi, I'm Ping!"), role page hero (`cheer` likely real, `think` mixed, `oops` caution),
  check page (`read`, result reacts), insights (`scan`), advertisers (`think`), status (`happy`), API (`read`), about (`wave`), 404 (`oops`), footer (`sleep`), empty search (`think`).
- Never: on a teal ground without a halo, small and outlined, a second mascot.

## Site-specific pieces (do not copy to other sites)
- **Header:** white bar, Ping face + "Role Radar" wordmark left, direct text links; the current page gets a radar
  **blip** (sunny dot with a soft ping ring) above the label instead of a pill tray. Action pill "Check an advert" right.
- **Phone tab bar:** floating white bar with a raised round **scope** button in the centre (Check) drawn as range rings;
  the active tab shows the blip dot under its icon. Tabs: Roles, Insights, Check, Advertisers, About.
- **Scenery seam:** "range rings": the hero closes with soft overlapping arcs in the ground colour and two tints,
  with faint dotted range-ring arcs, like the edge of a radar scope.
- **Footer:** a lagoon-to-lilac evening scope with a few blips, Ping asleep on a small white card, link columns,
  then "A portfolio project by Saïd Ourty" and the data credit.

## Page anatomy
- **Home:** hero (headline with "not six adverts." in violet, one sentence, primary pill "Browse real roles", white pill
  "Check an advert", Ping on a halo perched on a live "Today on the radar" card with real numbers); seam; roles section
  (filter card, role cards, Show more, RSS link); lilac band "How the score works" (sample score card from a real role + Ping think);
  butter band "Seen an advert somewhere else?" (Check card + Ping wave).
- **Role:** tinted page hero by verdict (mint / butter / peach) with the score badge and Ping reacting; cards below:
  why this score, salary, AI explanation, timeline, adverts table.
- **Check (tool):** white input card; result card in a tint with Ping reacting (cheer when clean, oops on warnings).
- **Insights / Advertisers / Status / API / About:** shared `PageHero` (title, one sentence, Ping pose, tint), white cards below.

## Motion
- Ping idle breathe (scale 1 to 1.025, 3.6 s) and blink every 5 s; the antenna blip pulses; `scan` pose ring sweeps.
- Hero entrance once: headline, card, Ping, under 0.9 s, transform only (content visible without it).
- Buttons and cards lift 1-2 px on hover. Reduced motion: `animation: none; transition: none`.

## Never
- House list: cream + serif, eyebrow or mono labels, border-left callouts, dark sections or dark mode,
  hard offset shadows, busy decoration, system font as the brand font, fonts from a CDN, em dashes in copy.
- Site-specific: no job-board blue, no red "danger" walls (warnings stay calm peach chips), no grids of logos.
- Anti-references: Citizenly and Yolkday pill-tray headers and full-width tab bars; Citizenly's periwinkle + bluebell pair.

## Shipped (Dec 2026)

- Tokens and components live in `wwwroot/app.css`; pages use classes and tokens only (no inline colours).
- Ping is `Components/Shared/PingArt.cs` (SVG function, 8 poses) rendered by `Ping.razor`; its face is the header mark and the favicon.
- Shared pieces: `PageHero` (tinted hero + halo Ping + seam), `Seam` (range-ring arcs), `Icon` (one 24 px rounded set).
- Role hero tint and Ping pose follow the verdict: mint/cheer, butter/think, peach/oops. Check results react the same way.
- Phone tab bar below 900 px with a raised Check scope; header links collapse into it.
- Reduced motion turns every animation and transition off, including the Blazor reconnect modal.
- Font: Onest variable (Latin, 33 KB, SIL OFL) self-hosted in `wwwroot/fonts` with its licence, preloaded in `App.razor`.
- Credit: the footer keeps "A portfolio project by Saïd Ourty" by owner decision, instead of the Scentro credit.
