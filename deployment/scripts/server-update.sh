#!/usr/bin/env bash
# Mise à jour exécutée sur le serveur par pipeline-deploy.sh. En cas d'échec, l'API revient à la version précédente.
set -euo pipefail
cd "$(dirname "$0")/.."
: "${COMPOSE_FICHIERS:?}" "${FICHIER_ENV:?}" "${MATHQUIZ_IMAGE_API:?}" "${MATHQUIZ_IMAGE_DB:?}"
export MATHQUIZ_IMAGE_API MATHQUIZ_IMAGE_DB
[ -f "$FICHIER_ENV" ] || { echo "deployment/$FICHIER_ENV manquant : préparer le serveur d'abord (docs/Deployment/Pipeline.md)." >&2; exit 1; }

arguments=()
for fichier in $COMPOSE_FICHIERS; do arguments+=(-f "$fichier"); done
compose() { docker compose "${arguments[@]}" --env-file "$FICHIER_ENV" "$@"; }
case " $COMPOSE_FICHIERS " in *" docker-compose.test.yml "*) proxy=caddy ;; *) proxy=nginx ;; esac

echo "-- Téléchargement des images"
compose pull db-deploy api

if [ -n "$(compose ps -q --status running sqlserver)" ]; then
  echo "-- Sauvegarde de la base (une par jour de la semaine)"
  # Variables lues dans le conteneur : le mot de passe ne passe pas par la ligne de commande du serveur.
  base=$(sed -n 's/^MATHQUIZ_DB_NAME=//p' "$FICHIER_ENV" | tail -1); base=${base:-MathQuiz}
  [[ "$base" =~ ^[A-Za-z0-9_]+$ ]] || { echo "Nom de base inattendu." >&2; exit 1; }
  # shellcheck disable=SC2016
  compose exec -T sqlserver sh -c 'SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" /opt/mssql-tools18/bin/sqlcmd -C -b -S localhost -U sa -Q "$1"' sh \
    "IF DB_ID(N'$base') IS NOT NULL BACKUP DATABASE [$base] TO DISK = N'/var/opt/mssql/data/avant-deploiement-$(date +%u).bak' WITH INIT, CHECKSUM"
fi

echo "-- Mise à jour"
precedente=$(cat .version-deployee 2>/dev/null || true)
# « up » attend la fin de db-deploy puis la bonne santé de l'API ; sinon il échoue.
if ! compose up -d --no-build --remove-orphans; then
  compose logs --tail 50 db-deploy api || true
  if [ -n "$precedente" ]; then
    echo "-- Échec : retour de l'API à $precedente" >&2
    MATHQUIZ_IMAGE_API=$precedente compose up -d --no-build --no-deps api
    compose restart "$proxy"
  fi
  exit 1
fi
compose restart "$proxy" # reprend la nouvelle adresse interne de l'API et la configuration copiée
printf '%s\n' "$MATHQUIZ_IMAGE_API" > .version-deployee
compose ps
