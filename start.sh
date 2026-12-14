#!/usr/bin/env bash
# Lance le front (Svelte) et le serveur .NET (+ postgres).
# Usage : bash start.sh            (dev local, Ctrl+C arrete tout)
#         bash start.sh --docker   (db + serveur + web via le docker-compose.yml de la racine)
set -e
cd "$(dirname "$0")"

if [ "$1" = "--docker" ]; then
  [ -f .env ] || cp .env.example .env
  # Trois variables décident de ce que la stack peut faire, et la première bloque tout au lieu de
  # dégrader. Un .env plus ancien qu'elle (un git pull sur un vieux dépôt) tombe là, avec un message
  # de compose qui ne dit pas quoi ajouter : le dire avant.
  cle=$(sed -n 's/^TOKEN_ENCRYPTION_KEY=//p' .env | head -n1)
  case "$cle" in
    ''|replace-with-*)
      echo "TOKEN_ENCRYPTION_KEY est vide (ou l'ancien placeholder) dans .env : docker compose refuse"
      echo "de partir sans clé, et la valeur de démo est déjà dans .env.example. Sinon :"
      echo "  sed -i \"s|^TOKEN_ENCRYPTION_KEY=.*|TOKEN_ENCRYPTION_KEY=\$(openssl rand -base64 32)|\" .env"
      exit 1
      ;;
  esac
  # Les deux autres ne bloquent pas le démarrage, elles coûtent plus tard : tout le monde déconnecté à
  # la première reprise, ou quota GitHub consommé par un seul workflow. Le lire au démarrage vaut mieux
  # que le lire à ce moment-là.
  grep -qE '^JWT_SECRET=[^[:space:]]+' .env \
    || echo "attention : JWT_SECRET vide -> clé de signature tirée au hasard à chaque démarrage, donc tout le monde est déconnecté au redémarrage."
  grep -qE '^GITHUB_TOKEN=[^[:space:]]+' .env \
    || echo "attention : GITHUB_TOKEN vide -> appels GitHub anonymes, 60 par heure pour toute la stack (un workflow au timer d'une minute les consomme)."
  # Le fournisseur OAuth2 de démo (service idp) est actif par défaut : docker-compose.yml donne une valeur à
  # chaque variable DEMO_IDP_*, donc un .env écrit avant leur existence démarre aussi. Il sert « gmail », et
  # un seul fournisseur peut servir un service : avec Google rempli en plus, le serveur refuse de démarrer.
  if grep -qE '^GOOGLE_OAUTH_CLIENT_ID=[^[:space:]]+' .env; then
    echo "attention : GOOGLE_OAUTH_CLIENT_ID rempli, mais le fournisseur de démo sert déjà « gmail » : le serveur refusera"
    echo "de démarrer. Retire les lignes Area__OAuth__demo__ du service server dans docker-compose.yml pour garder Google."
  else
    port=$(sed -n 's/^DEMO_IDP_PORT=//p' .env | head -n1)
    echo "-> Fournisseur OAuth2 de démo sur http://localhost:${port:-8090} (service « gmail »)"
  fi
  exec docker compose up --build
fi

pids=()
stop() {
  kill "${pids[@]}" 2>/dev/null || true
  [ "$started_db" = 1 ] && docker rm -f area-dev-db >/dev/null 2>&1 || true
}
started_db=0
trap stop EXIT INT TERM

# Postgres pour le dev local (conteneur jetable)
if command -v docker >/dev/null 2>&1; then
  echo "-> Postgres sur localhost:5432"
  docker rm -f area-dev-db >/dev/null 2>&1 || true
  docker run -d --name area-dev-db -p 5432:5432 -e POSTGRES_USER=area \
    -e POSTGRES_PASSWORD=area -e POSTGRES_DB=area postgres:19 >/dev/null
  started_db=1
else
  echo "-> Docker absent : lance Postgres toi-meme (voir explorations/README.md)"
fi

# Serveur .NET : seulement si le dossier existe et que dotnet est installe
if [ -d explorations/api ] && command -v dotnet >/dev/null 2>&1; then
  echo "-> Serveur sur http://localhost:8080"
  (cd explorations/api && dotnet run) &
  pids+=($!)
else
  echo "-> Pas de serveur a lancer (explorations/api absent ou dotnet non installe)"
fi

# Front
echo "-> Front sur http://localhost:5173"
cd explorations/web
[ -d node_modules ] || npm install
npm run dev &
pids+=($!)

wait
