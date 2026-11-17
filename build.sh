#!/usr/bin/env bash
# Builds Show Mode on this Linux server: runs the tests, then publishes the
# single-file Windows exe to dist/ShowMode.exe. Stops at the first failure.
set -euo pipefail
cd "$(dirname "$0")"

# The .NET SDK lives in ~/.dotnet (user-local install, no sudo).
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$PATH"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

# Commit hash goes into the exe's version ("0.1.0+abc1234"); "-dirty" if there are uncommitted changes.
commit="$(git rev-parse --short HEAD)"
git diff --quiet HEAD -- . 2>/dev/null || commit="${commit}-dirty"

echo "== Tests"
dotnet test tests/ShowMode.Tests -c Release

echo "== Publishing ShowMode.exe (commit $commit)"
rm -rf dist
dotnet publish src/ShowMode.App -c Release -o dist \
  -p:SourceRevisionId="$commit" -p:IncludeSourceRevisionInInformationalVersion=true
rm -f dist/*.pdb

echo
ls -lh dist/ShowMode.exe
echo "Done: dist/ShowMode.exe"
