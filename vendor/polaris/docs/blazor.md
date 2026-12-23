---
title: .NET Blazor
description: Run Polaris CMS with a Blazor Web App on .NET 10. The admin opens at /studio on your own domain and the posts render on the server in your own layout.
---

Polaris works with **Blazor Web Apps on .NET 10**. Polaris itself is written in TypeScript, so a Blazor site runs it as a second, small server and talks to it through a .NET library. Visitors and editors notice one site: the blog, `/studio`, the API and the images all open on your own domain.

> This copy comes with the source package. The folders named here are folders of that package. Read `INSTALL.md` first.

## How it fits together

| Part | What it does | Folder |
|---|---|---|
| **Your Blazor site** | Shows the pages. The only part that is open to the internet. | your project |
| **`Polaris.Cms.Blazor`** | The library: components for the blog, and a middleware that passes the admin, API and images through. | `packages/Polaris.Cms.Blazor` |
| **Polaris server** | The admin, the API, the MCP endpoint and a read API for the library. Needs Node 22.12 or newer. | `packages/polaris-server` |
| **PostgreSQL 16+** | Posts, images, keys, redirects and backups. | your database |

## Try the example

`examples/blazor` is a complete site in English and German with a Docker Compose file.

```bash
cd examples/blazor
cp .env.example .env    # then fill in the passwords
docker compose up --build
```

Open `http://localhost:5000/studio`, sign in and write a post. It appears at `http://localhost:5000/blog`.

## 1. Describe your site

Put a `polaris.config.json` next to your project. This is the smallest useful one:

```json
{
  "site": { "name": "Harbour Notes", "url": "https://example.com", "timeZone": "Europe/London" },
  "categories": [
    { "key": "guides", "label": "Guides", "description": "Step by step, from start to finish." },
    { "key": "news", "label": "News" }
  ],
  "pages": [
    { "title": "Home", "url": "/" },
    { "title": "About", "url": "/about" }
  ]
}
```

`site.color` sets the colour of the admin, for example `"color": "#1a4fd0"`. Leave it out for violet. The light and dark shades are worked out from it.

`pages` lists the pages that posts can link to. They also go into the sitemap. The server checks the file when it starts and names every mistake it finds.

## 2. Start the Polaris server

```bash
cd packages/polaris-server
npm ci && npm run build
POLARIS_CONFIG=/path/to/polaris.config.json npm start
```

It updates the database tables on every start. These variables set it up:

| Variable | Needed | What it is |
|---|---|---|
| `DATABASE_URL` | Yes | The PostgreSQL address. Add `?sslmode=disable` for a database on a private network without TLS. |
| `ADMIN_USERNAME`, `ADMIN_PASSWORD` | Yes | The admin's sign-in. |
| `STUDIO_SESSION_SECRET` | Recommended | A long random text. Changing it signs everyone out. |
| `POLARIS_CONTENT_KEY` | Recommended | A shared secret between the site and this server, for the read API. |
| `SITE_URL` | No | Replaces `site.url` from the file, for a test copy. |
| `INDEXNOW_KEY`, `CRON_SECRET`, `GOOGLE_SERVICE_ACCOUNT_JSON` | No | The same as on [other Polaris sites](/docs/deployment/#environment-variables). |
| `PORT` | No | 4321 if left out. |

Keep this server on your private network. Only your Blazor site needs to reach it.

## 3. Connect your Blazor site

Reference the library:

```bash
dotnet add reference /path/to/packages/Polaris.Cms.Blazor/Polaris.Cms.Blazor.csproj
```

Tell it where the server is, in `appsettings.json` or as environment variables (`Polaris__ServerUrl`, `Polaris__ContentKey`):

```json
{
  "Polaris": { "ServerUrl": "http://localhost:4321", "ContentKey": "the same as POLARIS_CONTENT_KEY" }
}
```

Add two lines to `Program.cs`:

```csharp
using Polaris.Cms.Blazor;

builder.Services.AddPolaris();

var app = builder.Build();
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UsePolaris();       // after the error pages, before the lines below
app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<App>();
```

If your site has its own sign-in, call `UseAuthentication` and `UseAuthorization` yourself, after `UsePolaris`. Otherwise your sign-in also guards `/studio`, which has its own.

Load the stylesheet in the head of `App.razor`:

```razor
<link rel="stylesheet" href="@Assets["_content/Polaris.Cms.Blazor/polaris.css"]" />
```

## 4. Add three pages

The routes are ordinary Blazor routes, so the posts appear inside your own layout.

```razor
@page "/blog"
<PolarisPostList />
```

```razor
@page "/blog/category/{Key}"
<PolarisPostList Category="@Key" />

@code { [Parameter] public required string Key { get; set; } }
```

```razor
@page "/blog/{Slug}"
<PolarisPost Slug="@Slug" />

@code { [Parameter] public required string Slug { get; set; } }
```

That is the whole set-up. The components also write the title, description, canonical address, share data and JSON-LD into the page's head. They are made for static server rendering, the default for Blazor pages.

## The components

| Component | Shows | Useful parameters |
|---|---|---|
| `PolarisPostList` | The blog index, a category or a tag, with paging | `Category`, `PageSize`, `Head` |
| `PolarisPost` | One post with key points, contents, author and related posts | `Slug`, `ShowRelated`, `Head`, content after the text |
| `PolarisLatestPosts` | The newest posts, for a home page | `Count`, `Category`, `HeadingLevel` |
| `PolarisCards` | Any list of posts as cards | `Posts`, `HeadingLevel` |
| `PolarisHead` | The head data alone, for your own templates | `Seo`, `Language` |

Colours and sizes follow your page. Change them with CSS variables:

```css
:root {
  --polaris-accent: #0b6e69;
  --polaris-width: 46rem;
  --polaris-radius: 6px;
}
```

For your own markup, inject `PolarisClient` and use the data directly:

```razor
@inject PolarisClient Polaris

@foreach (var post in _posts)
{
    <a href="@post.Url">@post.Title</a>
}

@code {
    private IReadOnlyList<PostSummary> _posts = [];
    protected override async Task OnInitializedAsync() =>
        _posts = (await Polaris.GetPostsAsync(category: "news", pageSize: 5))?.Items ?? [];
}
```

## What else the middleware does

- **Files for search engines and assistants.** RSS at `/blog/rss.xml`, `/sitemap.xml`, `/llms.txt` and a Markdown copy of each post at `/blog/<slug>.md`. A `sitemap.xml` or `llms.txt` of your own is used instead of these.
- **Redirects.** When you change the address of a live post, the old one redirects. The Redirects page in the admin works for the whole site.
- **One spelling per address.** `/blog/post/` redirects to `/blog/post`. Set `"trailingSlash": true` under `site` to turn that around.
- **Memory.** Posts are kept in memory for 60 seconds. Saving in the admin empties it, so changes show at once. If you run several copies of the site, the others follow within those 60 seconds. `Polaris:CacheFor` changes the time.
- **Outages.** If the Polaris server stops, posts that were read before stay online. Other posts answer 503, and the rest of the site is not affected.

## More languages

List the languages in `polaris.config.json`, and give each text per language:

```json
{
  "languages": [
    { "code": "en", "name": "English", "locale": "en-GB", "blogPath": "/blog" },
    { "code": "de", "name": "Deutsch", "locale": "de-DE", "blogPath": "/de/blog", "categoryPath": "/de/blog/thema" }
  ],
  "categories": [{ "key": "guides", "label": { "en": "Guides", "de": "Anleitungen" } }]
}
```

Then add the second address to each page, for example `@page "/de/blog/{Slug}"`. The components read the language from the address. Words such as "Related posts" are built in for English, German and Polish; `labels` in a language replaces them or adds another language.

## Agents and the API

Nothing is different here. Agents use `/api/cms/*` and `/api/mcp` on your own domain with a key from the admin. See [Using with AI agents](/docs/agents/) and the [API reference](/docs/api/).

## Limits

- **Blazor WebAssembly without a server is not supported.** The library needs an ASP.NET Core app in front of the Polaris server.
- **Share images are not drawn automatically.** A post uses its featured image, or `site.shareImage` from the config.
- **Categories live in the config file.** Restart the Polaris server after changing it.
