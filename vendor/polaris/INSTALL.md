# Polaris CMS for .NET Blazor: source package, 23 December 2026

MIT licence. Nothing here is on NuGet or npm yet, so install from these folders.

| Folder | What it is |
|---|---|
| `packages/polaris-server` | The admin, API and MCP endpoint. Runs as a second, private container (Node 24, Dockerfile included). |
| `packages/Polaris.Cms.Blazor` | The .NET 10 library: blog components and the middleware. |
| `nuget/Polaris.Cms.Blazor.0.1.0.nupkg` | The same library, already packed. |
| `examples/blazor` | A complete working site with Docker Compose. |
| `docs` | The guides. Start with `docs/blazor.md`. |

## Try it first (5 minutes, needs Docker)

```bash
cd examples/blazor
cp .env.example .env    # fill in every value; letters and digits only in DB_PASSWORD
docker compose up --build
```

Open http://localhost:5000/studio and sign in. Posts appear at http://localhost:5000/blog.

## Add it to your own site

1. Copy `packages/polaris-server` and `packages/Polaris.Cms.Blazor` into your repository, both unchanged.
2. Write a `polaris.config.json` (see `examples/blazor/polaris.config.json`). `site.color` sets the colour of the admin.
3. Give Polaris its own empty PostgreSQL 16+ database. Do not point it at your site's database.
4. Run `packages/polaris-server` as a container on the private network, port 4321, with the config mounted at
   `/config/polaris.config.json`. It creates and updates its tables when it starts.
   Needed: `DATABASE_URL`, `ADMIN_USERNAME`, `ADMIN_PASSWORD`. Also set `STUDIO_SESSION_SECRET` and `POLARIS_CONTENT_KEY`.
   Do not give this container a public domain. The Blazor site passes `/studio` through.
5. Reference the library:
   `dotnet add reference packages/Polaris.Cms.Blazor/Polaris.Cms.Blazor.csproj`
   Or use the packed file: put the `nuget` folder next to your project, add a `nuget.config` with
   `<configuration><packageSources><add key="polaris" value="./nuget" /></packageSources></configuration>`
   and run `dotnet add package Polaris.Cms.Blazor --version 0.1.0`.
6. Follow steps 3 and 4 of `docs/blazor.md`: settings, two lines in `Program.cs`, the stylesheet and three pages.

Coming from the older Next.js version of Polaris: it uses a different database, so posts do not move by themselves.
Copy them with the API (`docs/api.md`) and keep the same slugs, so the addresses stay the same.

Questions: hello@scentro.pl
