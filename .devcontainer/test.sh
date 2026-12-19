#!/usr/bin/env bash
# Runs the whole suite the way CI does (.github/workflows/ci.yml): a build, then the tests on SQLite plus the
# PostgreSQL tests, then the database-backed tests again on PostgreSQL. Needs ROLERADAR_TEST_POSTGRES (set by
# docker-compose.test.yml). CI=true makes a missing PostgreSQL fail the run instead of skipping its tests.
#
# The checkout is copied to /work first, without bin, obj and .git, so a Linux build never touches the Windows
# build's output and the source is never changed.
set -euo pipefail

src="${1:-/workspaces/roleradar}"
work=/work
: "${ROLERADAR_TEST_POSTGRES:?set ROLERADAR_TEST_POSTGRES to a PostgreSQL connection string}"
export CI=true DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

rm -rf "$work" && mkdir -p "$work"
tar -C "$src" --exclude=./.git --exclude=./.claude --exclude=bin --exclude=obj --exclude=TestResults -cf - . | tar -C "$work" -xf -
cd "$work"

dotnet restore
dotnet build --no-restore -c Release
echo "== Tests (SQLite, plus the PostgreSQL tests)"
dotnet test --no-build -c Release
echo "== Tests on PostgreSQL"
ROLERADAR_TEST_DB=postgres dotnet test --no-build -c Release --filter "Database!=PostgreSQL"
echo "== All tests passed"
