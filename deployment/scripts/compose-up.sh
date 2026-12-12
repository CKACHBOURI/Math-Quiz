#!/usr/bin/env bash
# Démarre la pile complète (SQL Server, déploiement DACPAC, API, Nginx). Usage : ./compose-up.sh [--prod]
set -euo pipefail
cd "$(dirname "$0")/.."
[ -f .env ] || { echo "Créez deployment/.env à partir de .env.example"; exit 1; }
if [ "${1:-}" = "--prod" ]; then
  docker compose -f docker-compose.yml --env-file .env up -d --build
else
  docker compose --env-file .env up -d --build
fi
docker compose ps
