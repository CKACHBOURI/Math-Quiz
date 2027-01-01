#!/usr/bin/env bash
# Déploiement depuis le pipeline (.github/workflows/deploy.yml) : copie la configuration et les contenus sur le serveur,
# puis lance server-update.sh. SIMULATION=true (par défaut) : les commandes sont affichées, aucune n'est exécutée.
set -euo pipefail
cd "$(dirname "$0")/../.."
: "${SERVEUR:?}" "${DOMAINE:?}" "${COMPOSE_FICHIERS:?}" "${FICHIER_ENV:?}" "${IMAGE_API:?}" "${IMAGE_DB:?}"
simulation=${SIMULATION:-true}
dossier=/opt/mathquiz

if [ "$simulation" != true ] && [[ "$SERVEUR" == *.example || "$DOMAINE" == *.example ]]; then
  echo "Serveur fictif ($SERVEUR) : déploiement refusé." >&2; exit 1
fi

etape() { printf '\n== %s\n' "$1"; }
executer() {
  if [ "$simulation" = true ]; then printf '[simulation]'; printf ' %q' "$@"; echo; else "$@"; fi
}

etape "1. Copier la configuration et les exercices (les secrets et certificats du serveur ne sont pas touchés)"
executer rsync -a --delete --exclude '.env' --exclude '.env.*' --exclude 'nginx/certs' --exclude '.version-deployee' \
  deployment/ "$SERVEUR:$dossier/deployment/"
executer rsync -a --delete content/ "$SERVEUR:$dossier/content/"

etape "2. Autoriser le serveur à télécharger les images"
if [ "$simulation" = true ]; then
  echo "[simulation] docker login ghcr.io sur $SERVEUR (jeton temporaire du pipeline)"
else
  printf '%s' "${REGISTRE_JETON:?}" | ssh "$SERVEUR" docker login ghcr.io -u "${REGISTRE_UTILISATEUR:?}" --password-stdin
fi

etape "3. Sauvegarder la base, mettre à jour son schéma, puis l'API et la page du jeu"
printf -v commande '%q ' env "COMPOSE_FICHIERS=$COMPOSE_FICHIERS" "FICHIER_ENV=$FICHIER_ENV" \
  "MATHQUIZ_IMAGE_API=$IMAGE_API" "MATHQUIZ_IMAGE_DB=$IMAGE_DB" bash "$dossier/deployment/scripts/server-update.sh"
code=0
executer ssh "$SERVEUR" "$commande" || code=$?
executer ssh "$SERVEUR" docker logout ghcr.io
[ "$code" -eq 0 ] || { echo "Échec de la mise à jour du serveur (code $code)." >&2; exit "$code"; }

etape "4. Vérifier que l'API répond depuis Internet"
if [ "$simulation" = true ]; then
  echo "[simulation] https://$DOMAINE/api/v1/account doit répondre 401 (API en marche, accès protégé)"
  exit 0
fi
for _ in $(seq 1 12); do
  reponse=$(curl -s -o /dev/null -w '%{http_code}' --max-time 10 "https://$DOMAINE/api/v1/account" || true)
  [ "$reponse" = 401 ] && { echo "API joignable."; exit 0; }
  sleep 5
done
echo "L'API ne répond pas comme prévu (dernier code : $reponse)." >&2
exit 1
