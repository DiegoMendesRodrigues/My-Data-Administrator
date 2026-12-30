#!/usr/bin/env bash
# Takes the screenshots of the user manual in the six languages.
# Usage: generate-manual-screenshots.sh [output-folder]   (default: artifacts/manual-img)
set -uo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$root" || exit 1
output="${1:-artifacts/manual-img}"
failed=()

for culture in pt-BR pt-PT en es de fr; do
  echo "== $culture"
  if ! MDA_MANUAL_SCREENSHOTS="$output" MDA_MANUAL_CULTURE="$culture" \
    dotnet test --project tests/UI/UI.Smoke/UI.Smoke.csproj -c Release --filter-class "*ManualScreenshots"; then
    failed+=("$culture")
  fi
done

if [ "${#failed[@]}" -gt 0 ]; then
  echo "Screenshots failed for: ${failed[*]}" >&2
  exit 1
fi
