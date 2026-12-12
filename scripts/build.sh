#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
dotnet build "$root/${1:-MathQuest.sln}" -v:q -clp:NoSummary
