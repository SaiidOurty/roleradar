# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

# Restore first so package downloads are cached between builds.
COPY JobSignal.slnx ./
COPY src/JobSignal.Core/JobSignal.Core.csproj src/JobSignal.Core/
COPY src/JobSignal.Infrastructure/JobSignal.Infrastructure.csproj src/JobSignal.Infrastructure/
COPY src/JobSignal.Web/JobSignal.Web.csproj src/JobSignal.Web/
RUN dotnet restore src/JobSignal.Web/JobSignal.Web.csproj

COPY src/ src/
RUN dotnet publish src/JobSignal.Web/JobSignal.Web.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_RUNNING_IN_CONTAINER=true \
    ConnectionStrings__JobSignal="Data Source=/app/data/jobsignal.db"
COPY --from=build /app .
# SQLite fallback writes here when no PostgreSQL connection string is set.
RUN mkdir -p /app/data && chown -R app:app /app/data
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "JobSignal.Web.dll"]
