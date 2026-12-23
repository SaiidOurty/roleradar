# Polaris CMS (vendored)

Role Radar's blog CMS (#152). Copied unchanged from Scentro's source package `polaris-cms-blazor-2026-12-23.zip`
(MIT licence, see `LICENSE`): nothing is published to NuGet or npm, so the source lives here.

- `polaris-server/`: the Polaris server (Astro on Node 24, its own PostgreSQL). Built by `polaris/Dockerfile` at the
  repository root, which adds Role Radar's `polaris/polaris.config.json`.
- `Polaris.Cms.Blazor/`: the .NET client, components and proxy middleware, referenced by `RoleRadar.Web`.
- `docs/`, `INSTALL.md`: the vendor's documentation, for the admin, the API and the MCP endpoint.

To update: replace both folders with the new package's `packages/polaris-server` and `packages/Polaris.Cms.Blazor`
unchanged, then check `polaris/Dockerfile` still mirrors `polaris-server/Dockerfile` (PolarisDeployTests checks the
base image) and run the whole test suite.
