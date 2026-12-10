# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

# Restore first so package downloads are cached between builds.
COPY RoleRadar.slnx ./
COPY src/RoleRadar.Core/RoleRadar.Core.csproj src/RoleRadar.Core/
COPY src/RoleRadar.Infrastructure/RoleRadar.Infrastructure.csproj src/RoleRadar.Infrastructure/
COPY src/RoleRadar.Web/RoleRadar.Web.csproj src/RoleRadar.Web/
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
ENTRYPOINT ["dotnet", "RoleRadar.Web.dll"]
