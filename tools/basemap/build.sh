#!/usr/bin/env bash
# Builds the UK basemap for the roles map (#88): an extract of a Protomaps daily build, cut to a rough UK outline
# (tools/basemap/uk.geojson) and capped at zoom 12 (about 306 MB on the 2026-12-17 build). See docs/map-tiles.md.
#
# Needs the pmtiles tool (https://github.com/protomaps/go-pmtiles/releases): check the download against the release
# asset's SHA-256 digest. Never commit the tool or the output, and never put either in the Docker image.
#
# Usage: tools/basemap/build.sh [BUILD_DATE] [OUTPUT]
#   BUILD_DATE  a Protomaps daily build, yyyymmdd (default: the one the live file was built from)
#   OUTPUT      where to write the archive (default: ./uk.pmtiles)
set -euo pipefail

BUILD_DATE="${1:-20261217}"
OUTPUT="${2:-uk.pmtiles}"
MAX_ZOOM=12
HERE="$(cd "$(dirname "$0")" && pwd)"
SOURCE="https://build.protomaps.com/${BUILD_DATE}.pmtiles"

echo "Measuring ${SOURCE} at zoom ${MAX_ZOOM} (dry run, downloads only the index)..."
pmtiles extract "$SOURCE" "$OUTPUT" --region="$HERE/uk.geojson" --maxzoom="$MAX_ZOOM" --dry-run

read -r -p "Download it to ${OUTPUT}? [y/N] " answer
[[ "$answer" == [yY] ]] || { echo "Stopped before downloading."; exit 1; }

pmtiles extract "$SOURCE" "$OUTPUT" --region="$HERE/uk.geojson" --maxzoom="$MAX_ZOOM"
pmtiles show "$OUTPUT" | head -8
echo "Built ${OUTPUT} from build ${BUILD_DATE}. Publish it as a release and update the map-fetch step (docs/map-tiles.md)."
