#!/usr/bin/env bash
# Lance l'API + la page de test en développement sur SQLite (pas de SQL Server local à authentification Windows sous
# Linux/macOS). Ouvrir ensuite http://localhost:5080
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
dotnet run --project "$root/src/MathQuest.WebApi/MathQuest.WebApi.csproj" --launch-profile "http - SQLite (fichier local)"
