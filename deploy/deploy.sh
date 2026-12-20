#!/usr/bin/env bash
# Host side of a deployment: brings the API and the web client to one image tag. Runs as an
# unprivileged user that can use Docker; nothing here needs root.
#
#   bash deploy/deploy.sh --tag <tag> [--prefix <registry/namespace>] [--dry-run] [--no-auto-rollback]
#
# What it does, in order:
#   1. checks the inputs and that the host has its .env
#   2. validates the compose files and pulls the two images of the tag
#   3. makes sure the database exists WITHOUT recreating it ("up --no-recreate db")
#   4. restarts server, then web, on the new images, each with "--no-deps --no-build", and waits
#      until the container reports healthy
#   5. records the tag; if a step fails, puts the previous tag back and exits non-zero
#
# The database container is never recreated and its volume is never touched: db is only ever named
# in step 3, and no command here removes a volume or a container of it.
#
# --dry-run prints every command that would run on the host and changes nothing, not even the state
# files. It does not need Docker.
#
# Environment:
#   AREA_IMAGE_PREFIX  registry and namespace of the images (or --prefix). Unset: the one of the
#                      last deployment.
#   AREA_PROJECT       compose project name. Unset: COMPOSE_PROJECT_NAME of the host's .env, else
#                      "area". It decides the name of the database volume (<project>_db_data), so it
#                      must stay the same from one deployment to the next, and match a stack that
#                      was started by hand before.
#   AREA_HEALTH_TIMEOUT  seconds to wait for a service to become healthy, default 180
#   AREA_DEPLOY_STATE  where the history is kept, default <repository>/.deploy-state (or --state-dir)
set -euo pipefail

tag=""
dry_run=false
auto_rollback=true
while [ $# -gt 0 ]; do
  case "$1" in
    --tag) tag=${2:-}; shift ;;
    --dry-run) dry_run=true ;;
    --no-auto-rollback) auto_rollback=false ;;
    --prefix) AREA_IMAGE_PREFIX=${2:-}; shift ;;
    --state-dir) AREA_DEPLOY_STATE=${2:-}; shift ;;
    *) echo "deploy.sh: unknown argument: $1" >&2; exit 2 ;;
  esac
  shift
done

die() { echo "deploy.sh: $*" >&2; exit 2; }
log() { printf '== %s\n' "$*"; }

root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
cd "$root"
state=${AREA_DEPLOY_STATE:-$root/.deploy-state}
timeout=${AREA_HEALTH_TIMEOUT:-180}

[[ "$tag" =~ ^[A-Za-z0-9_][A-Za-z0-9_.-]{0,127}$ ]] || die "--tag is missing or is not a valid image tag: '$tag'"

prefix=${AREA_IMAGE_PREFIX:-}
if [ -z "$prefix" ] && [ -r "$state/prefix" ]; then prefix=$(cat "$state/prefix"); fi
prefix=${prefix,,}   # registries want lower case, and deploy/images.sh pushed it lower-cased
[[ "$prefix" =~ ^[a-z0-9][a-z0-9._:/-]*$ ]] || die "set AREA_IMAGE_PREFIX (lower case registry path)"

export AREA_IMAGE_PREFIX="$prefix"
# The project name decides the name of the database volume, so it is pinned: first AREA_PROJECT, then
# a COMPOSE_PROJECT_NAME line of the host's .env (Compose reads that one itself), else "area".
# Without this it would be the name of the directory the files were copied to.
if [ -n "${AREA_PROJECT:-}" ]; then
  export COMPOSE_PROJECT_NAME="$AREA_PROJECT"
elif ! grep -qs '^COMPOSE_PROJECT_NAME=' .env; then
  export COMPOSE_PROJECT_NAME=area
fi
compose=(docker compose -f docker-compose.yml -f deploy/compose.images.yml)

current=""
if [ -r "$state/current" ]; then current=$(cat "$state/current"); fi

run() {
  if $dry_run; then
    printf '+'; printf ' %q' "$@"; printf '\n'
  else
    "$@"
  fi
}

# Healthy means the container's own compose healthcheck passes, the same one a developer sees in
# "docker compose ps". The server's check covers the database, so "server healthy" includes it.
wait_healthy() { # wait_healthy <service>
  local service=$1 id status
  if $dry_run; then
    echo "+ wait until the $service container reports healthy (up to ${timeout}s)"
    return 0
  fi
  local deadline=$((SECONDS + timeout))
  while [ "$SECONDS" -lt "$deadline" ]; do
    id=$("${compose[@]}" ps -q "$service" 2>/dev/null | head -n 1)
    if [ -n "$id" ]; then
      status=$(docker inspect -f '{{if .State.Health}}{{.State.Health.Status}}{{else}}none{{end}}' "$id" 2>/dev/null || echo unknown)
      if [ "$status" = healthy ]; then
        echo "$service is healthy"
        return 0
      fi
    fi
    sleep 3
  done
  echo "deploy.sh: $service did not become healthy within ${timeout}s" >&2
  return 1
}

apply() { # apply <tag>: steps 2 to 4
  export AREA_TAG=$1
  log "validate the compose files for $AREA_TAG"
  run "${compose[@]}" config --quiet || return 1
  log "pull the images of $AREA_TAG"
  run "${compose[@]}" pull server web || return 1
  log "make sure the database exists (never recreated)"
  run "${compose[@]}" up -d --no-recreate db || return 1
  wait_healthy db || return 1
  log "restart the API on $AREA_TAG"
  run "${compose[@]}" up -d --no-deps --no-build server || return 1
  wait_healthy server || return 1
  log "restart the web client on $AREA_TAG"
  run "${compose[@]}" up -d --no-deps --no-build web || return 1
  wait_healthy web || return 1
}

log "deploying tag $tag (prefix $prefix, project ${COMPOSE_PROJECT_NAME:-from .env}, currently ${current:-nothing recorded})"
$dry_run && echo "(dry run: the commands below are printed, not executed)"

if ! $dry_run && [ ! -f .env ]; then
  die ".env is missing in $root. It holds this host's secrets and is created by hand, once (README, Deployment)."
fi

if ! $dry_run; then
  mkdir -p "$state"
  exec 9>"$state/lock"
  flock -n 9 || die "another deployment is running on this host"
fi

if apply "$tag"; then
  log "record $tag as the running release"
  if $dry_run; then
    shown=${state#"$root"/}
    echo "+ write $shown/current and $shown/prefix, append \"<time> $tag\" to $shown/history"
  else
    echo "$tag" >"$state/current"
    echo "$prefix" >"$state/prefix"
    echo "$(date -u +%Y-%m-%dT%H:%M:%SZ) $tag" >>"$state/history"
  fi
  log "done: $tag"
  exit 0
fi

echo "deploy.sh: deployment of $tag FAILED" >&2
if $auto_rollback && [ -n "$current" ] && [ "$current" != "$tag" ]; then
  log "putting the previous release $current back"
  if apply "$current"; then
    echo "deploy.sh: $current is running again; $tag is not" >&2
  else
    echo "deploy.sh: $current could not be restored either: look at 'docker compose ps' and the logs" >&2
  fi
else
  echo "deploy.sh: no previous release to go back to (or rollback disabled); the host is left as it is" >&2
fi
exit 1
