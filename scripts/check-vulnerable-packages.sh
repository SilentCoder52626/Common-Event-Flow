#!/usr/bin/env bash
# Fails if any direct or transitive NuGet package has a known vulnerability (PRD §10.3, §18.3).
# Used by CI; run locally after changing package references. Requires a prior `dotnet restore`.
set -euo pipefail
cd "$(dirname "$0")/../backend"

report="$(dotnet list EventFlow.sln package --vulnerable --include-transitive 2>&1)"
echo "$report"

if grep -q "has the following vulnerable packages" <<<"$report"; then
  echo "::error::Vulnerable NuGet packages found. Upgrade them (see 'dotnet nuget why <package>')."
  exit 1
fi
echo "No vulnerable packages found."
