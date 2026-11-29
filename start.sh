#!/usr/bin/env bash
# Lance le front (Svelte) et, s'il existe, le serveur .NET.
# Usage : bash start.sh      (Ctrl+C arrête tout)
set -e
cd "$(dirname "$0")"

pids=()
stop() { kill "${pids[@]}" 2>/dev/null || true; }
trap stop EXIT INT TERM

# Serveur .NET : seulement si le dossier existe et que dotnet est installé
if [ -d explorations/api ] && command -v dotnet >/dev/null 2>&1; then
  echo "→ Serveur sur http://localhost:8080"
  (cd explorations/api && dotnet run) &
  pids+=($!)
else
  echo "→ Pas de serveur à lancer (explorations/api absent ou dotnet non installé)"
fi

# Front
echo "→ Front sur http://localhost:5173"
cd explorations/web
[ -d node_modules ] || npm install
npm run dev &
pids+=($!)

wait
