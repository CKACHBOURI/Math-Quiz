#!/usr/bin/env bash
# Compile puis exécute tous les tests (moteur, unitaires, intégration, architecture).
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
dotnet build "$root/MathQuiz.sln" -c Debug
dotnet test "$root/MathQuiz.sln" --no-build
