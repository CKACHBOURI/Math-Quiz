#!/usr/bin/env bash
# Compile puis exécute tous les tests (moteur, unitaires, intégration, architecture).
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
dotnet build "$root/MathQuest.sln" -c Debug
dotnet test "$root/MathQuest.sln" --no-build
