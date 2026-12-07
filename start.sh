#!/usr/bin/env bash
# Lance le front (Svelte) et le serveur .NET (+ postgres).
# Usage : bash start.sh            (dev local, Ctrl+C arrete tout)
#         bash start.sh --docker   (db + serveur + web via le docker-compose.yml de la racine)
set -e
cd "$(dirname "$0")"

if [ "$1" = "--docker" ]; then
  [ -f .env ] || cp .env.example .env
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
