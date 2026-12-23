# Polaris CMS for .NET Blazor

The blog and admin of [Polaris CMS](https://polaris.scentro.pl) in a Blazor Web App (.NET 10). The admin opens at
`/studio` on your own domain; the posts are server-rendered by components inside your own layout.

It needs a running Polaris server (`packages/polaris-server`) and PostgreSQL. Set-up guide: `/docs/blazor` on the
docs site; a complete site: `examples/blazor`.

```csharp
builder.Services.AddPolaris();                       // "Polaris": { "ServerUrl": "http://localhost:4321" }
app.UseStatusCodePagesWithReExecute("/not-found");
app.UsePolaris();                                    // before UseAuthentication, UseAuthorization and UseAntiforgery
```

```razor
@page "/blog/{Slug}"
<PolarisPost Slug="@Slug" />
```

Not published on NuGet yet: reference the project from this repository.
