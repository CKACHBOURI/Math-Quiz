#!/usr/bin/env bash
# Serveur de test privé. À lancer sur le serveur Linux, voir docs/Deployment/Serveur-de-test.md.
#   bash test-server.sh init      crée deployment/.env.test (questions + mots de passe SQL tirés au hasard)
#   bash test-server.sh start     construit et démarre (aussi pour mettre à jour après « git pull »)
#   bash test-server.sh status | logs | stop
set -euo pipefail
cd "$(dirname "$0")/.."
self="bash deployment/scripts/test-server.sh"
env_file=.env.test
compose() { docker compose -f docker-compose.yml -f docker-compose.test.yml --env-file "$env_file" "$@"; }
need_env() { [ -f "$env_file" ] || { echo "Lancez d'abord : $self init" >&2; exit 1; }; }

case "${1:-}" in
  init)
    [ ! -e "$env_file" ] || { echo "$env_file existe déjà : rien n'est modifié." >&2; exit 1; }
    echo "Licence SQL Server : https://go.microsoft.com/fwlink/?linkid=857698"
    read -rp "Acceptez-vous cette licence ? (oui/non) " licence
    [ "$licence" = oui ] || { echo "Arrêt : licence non acceptée." >&2; exit 1; }
    read -rp "Nom de domaine du test (ex. test.exemple.fr) : " domain
    [[ "$domain" =~ ^[a-z0-9-]+(\.[a-z0-9-]+)+$ ]] || { echo "Nom de domaine invalide (sans https:// ni /)." >&2; exit 1; }
    read -rp "Identifiant commun des testeurs [famille] : " user
    user=${user:-famille}
    [[ "$user" =~ ^[A-Za-z0-9_-]+$ ]] || { echo "Identifiant : lettres, chiffres, - et _ seulement." >&2; exit 1; }
    read -rsp "Mot de passe commun des testeurs (10 caractères minimum) : " password; echo
    [ "${#password}" -ge 10 ] || { echo "Mot de passe trop court." >&2; exit 1; }
    hash=$(printf '%s\n' "$password" | docker run --rm -i caddy:2-alpine caddy hash-password)
    [[ "$hash" == \$2* ]] || { echo "Le mot de passe n'a pas pu être chiffré." >&2; exit 1; }
    sa_password="$(openssl rand -hex 20)_Aa1"
    app_password="$(openssl rand -hex 20)_Aa1"
    umask 077
    # Apostrophes autour du hachage : il contient des « $ » que Docker Compose interpréterait.
    cat > "$env_file" <<EOF
# Créé par test-server.sh. Contient des secrets : ne jamais le copier dans Git.
MSSQL_ACCEPT_EULA=Y
MSSQL_PID=Express
MSSQL_SA_PASSWORD=$sa_password
MATHQUIZ_DB_NAME=MathQuiz
MATHQUIZ_DB_USER=mathquiz_app
MATHQUIZ_DB_PASSWORD=$app_password
MATHQUIZ_TEST_DOMAIN=$domain
MATHQUIZ_TEST_USER=$user
MATHQUIZ_TEST_PASSWORD_HASH='$hash'
MATHQUIZ_PUBLIC_BASE_URL=https://$domain
MATHQUIZ_SITE_BASE_URL=https://$domain
# Envoi des e-mails : à compléter pour permettre la création de comptes parents (le mode invité n'en a pas besoin).
MATHQUIZ_EMAIL_FROM=no-reply@$domain
MATHQUIZ_SMTP_HOST=
MATHQUIZ_SMTP_PORT=587
MATHQUIZ_SMTP_USER=
MATHQUIZ_SMTP_PASSWORD=
EOF
    echo "Créé : deployment/$env_file. Ensuite : $self start"
    ;;
  start)
    need_env
    compose up -d --build
    compose ps
    ;;
  status) need_env; compose ps --all ;;
  logs) need_env; compose logs --tail 200 "${@:2}" ;;
  stop) need_env; compose down ;; # les données restent dans les volumes Docker
  *) echo "Usage : $self init | start | status | logs [service] | stop" >&2; exit 1 ;;
esac
