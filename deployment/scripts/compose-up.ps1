# Démarre la pile complète (SQL Server, déploiement DACPAC, API, Nginx). Usage : ./compose-up.ps1 [-Prod]
param([switch]$Prod)
Set-Location (Join-Path $PSScriptRoot '..')
if (-not (Test-Path .env)) { Write-Error "Créez deployment/.env à partir de .env.example"; exit 1 }
if ($Prod) { docker compose -f docker-compose.yml --env-file .env up -d --build } else { docker compose --env-file .env up -d --build }
docker compose ps
