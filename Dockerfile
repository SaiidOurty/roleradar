# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

# Restore first so package downloads are cached between builds.
COPY RoleRadar.slnx ./
COPY src/RoleRadar.Core/RoleRadar.Core.csproj src/RoleRadar.Core/
COPY src/RoleRadar.Infrastructure/RoleRadar.Infrastructure.csproj src/RoleRadar.Infrastructure/
COPY src/RoleRadar.Web/RoleRadar.Web.csproj src/RoleRadar.Web/
# The Polaris CMS client (#152), vendored: small, so copied whole for the restore.
COPY vendor/polaris/Polaris.Cms.Blazor/ vendor/polaris/Polaris.Cms.Blazor/
RUN dotnet restore src/RoleRadar.Web/RoleRadar.Web.csproj

COPY src/ src/
# No --no-restore: publish needs its own restore pass to pull the Blazor framework
# assets package (blazor.web.js); without it the interactive UI never starts.
RUN dotnet publish src/RoleRadar.Web/RoleRadar.Web.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_RUNNING_IN_CONTAINER=true \
    ConnectionStrings__RoleRadar="Data Source=/app/data/roleradar.db"
COPY --from=build /app .
# SQLite fallback writes here when no PostgreSQL connection string is set.
RUN mkdir -p /app/data && chown -R app:app /app/data
USER app
EXPOSE 8080
# The runtime image has no curl or wget, so bash's /dev/tcp asks /health directly. Coolify and Traefik use this:
# a container that never turns healthy gets no traffic, so a broken build can't replace a working one.
HEALTHCHECK --interval=30s --timeout=5s --start-period=60s --start-interval=2s --retries=3 \
    CMD ["bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8080 && printf 'GET /health HTTP/1.1\\r\\nHost: localhost\\r\\nConnection: close\\r\\n\\r\\n' >&3 && head -n1 <&3 | grep -q ' 200 '"]
ENTRYPOINT ["dotnet", "RoleRadar.Web.dll"]
