#!/usr/bin/env bash
# Every page and API route answers as expected and nothing is logged as failing: catches a page that compiles but throws
# when it renders, which unit tests don't cover.
# Usage: check-pages.sh <base url> <container>
base="$1"
container="$2"
failed=0
check() {
  code=$(curl -s -o /dev/null -w '%{http_code}' "$base$2")
  if [ "$code" = "$1" ]; then echo "ok   $code $2"; else echo "FAIL $code $2 (expected $1)"; failed=1; fi
}
for page in / "/?category=all" "/?category=python" /insights "/insights?category=all" /advertisers \
            "/advertisers?category=all&sort=reposts" "/advertisers?sort=name&dir=desc" "/advertisers?sort=type" /applied /check /status /about /api-docs /jobs/dotnet "/jobs/no-such-type" /jobs/in/london "/jobs/in/atlantis" /jobs/dotnet/in/london \
            /api/stats /api/categories "/api/roles?mode=remote" "/api/history?category=all" "/feed.xml?verdict=likelyreal"; do
  check 200 "$page"
done
# Functional health: the smoke runs serve demo data from a reachable database, so it must report Healthy.
check 200 /health/details
if curl -s "$base/health/details" | grep -q '^{"status":"Healthy"'; then echo "ok   /health/details reports Healthy"
else echo "FAIL /health/details doesn't report Healthy: $(curl -s "$base/health/details")"; failed=1; fi
for bad in "/api/roles?mode=2" "/api/roles?category=nope" "/feed.xml?ir35=maybe"; do
  check 400 "$bad"
done
role=$(curl -s "$base/api/roles" | grep -o '"id":"[^"]*"' | head -1 | cut -d'"' -f4)
[ -n "$role" ] && check 200 "/roles/$role" || { echo "FAIL no role to open"; failed=1; }
if docker logs "$container" 2>&1 | grep -E '^fail:|Unhandled exception'; then failed=1; fi
[ $failed -eq 0 ] || { docker logs "$container" | tail -80; exit 1; }
