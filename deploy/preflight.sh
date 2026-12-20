#!/usr/bin/env bash
# Pre-flight check, run by the pipeline before it touches the host. Every check runs, then the
# failed ones are listed by name; the exit status is non-zero if any failed, so the deployment
# does not start.
#
#   bash deploy/preflight.sh --tag <tag> [--prefix <registry/namespace>] [--health-url <url>]
#                            [--checks compose,tags,health] [--retries <n>]
#
#   compose  docker-compose.yml and deploy/compose.images.yml parse together, define db, server and
#            web, resolve to exactly the two images of this tag, and contain no build section
#   tags     both images of this tag exist in the registry (needs a prior "docker login" when the
#            registry is private)
#   health   the health endpoint answers 2xx. The pipeline points it at the stack that is running
#            now, so a deployment never starts on top of a host that is already unhealthy; the
#            first deployment, where nothing runs yet, leaves this check out.
#
# Environment:
#   AREA_IMAGE_PREFIX  registry and namespace of the images, as in deploy/compose.images.yml
#                      (--prefix does the same)
#
# Nothing here starts, stops or builds anything: it reads configuration, asks the registry and does
# one HTTP GET.
set -uo pipefail

tag=""
health_url=""
checks="compose,tags,health"
retries=1
while [ $# -gt 0 ]; do
  case "$1" in
    --tag) tag=${2:-}; shift ;;
    --health-url) health_url=${2:-}; shift ;;
    --checks) checks=${2:-}; shift ;;
    --retries) retries=${2:-}; shift ;;
    --prefix) AREA_IMAGE_PREFIX=${2:-}; shift ;;
    *) echo "preflight.sh: unknown argument: $1" >&2; exit 2 ;;
  esac
  shift
done

root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
cd "$root" || exit 2

failed=()
has() { [[ ",$checks," == *",$1,"* ]]; }

fail() { # fail <check> <reason>
  failed+=("$1")
  echo "FAIL  $1: $2"
  if [ -n "${GITHUB_ACTIONS:-}" ]; then echo "::error title=pre-flight check failed: $1::$2"; fi
}
pass() { echo "PASS  $1: $2"; }

if has compose || has tags; then
  [[ "$tag" =~ ^[A-Za-z0-9_][A-Za-z0-9_.-]{0,127}$ ]] || { echo "preflight.sh: --tag is missing or is not a valid image tag: '$tag'" >&2; exit 2; }
  AREA_IMAGE_PREFIX=${AREA_IMAGE_PREFIX:-}
  AREA_IMAGE_PREFIX=${AREA_IMAGE_PREFIX,,}   # deploy/images.sh pushed the images under the lower-cased prefix
  [[ "$AREA_IMAGE_PREFIX" =~ ^[a-z0-9][a-z0-9._:/-]*$ ]] || { echo "preflight.sh: set AREA_IMAGE_PREFIX (lower case registry path)" >&2; exit 2; }
  server_image="$AREA_IMAGE_PREFIX/area-server:$tag"
  web_image="$AREA_IMAGE_PREFIX/area-web:$tag"
  export AREA_TAG="$tag" AREA_IMAGE_PREFIX
fi

compose_files=(-f docker-compose.yml -f deploy/compose.images.yml)

if has compose; then
  # --env-file .env.example: the template that ships with the repository fills the variables
  # docker-compose.yml refuses to run without, so this works on a runner that has no .env.
  if ! rendered=$(docker compose "${compose_files[@]}" --env-file .env.example config 2>&1); then
    fail compose "the compose files do not parse: $(printf '%s' "$rendered" | head -n 3 | tr '\n' ' ')"
  else
    problems=()
    services=$(docker compose "${compose_files[@]}" --env-file .env.example config --services 2>&1 | sort | tr '\n' ' ')
    [ "$services" = "db server web " ] || problems+=("services are '$services', expected 'db server web '")
    images=$(docker compose "${compose_files[@]}" --env-file .env.example config --images 2>&1)
    grep -qxF "$server_image" <<<"$images" || problems+=("server does not resolve to $server_image")
    grep -qxF "$web_image" <<<"$images" || problems+=("web does not resolve to $web_image")
    if grep -q '^[[:space:]]*build:' <<<"$rendered"; then problems+=("a service still has a build section"); fi
    if [ ${#problems[@]} -eq 0 ]; then
      pass compose "parses; db + server + web; $server_image and $web_image; no build section"
    else
      fail compose "$(IFS='; '; echo "${problems[*]}")"
    fi
  fi
fi

if has tags; then
  missing=()
  for image in "$server_image" "$web_image"; do
    docker manifest inspect "$image" >/dev/null 2>&1 || missing+=("$image")
  done
  if [ ${#missing[@]} -eq 0 ]; then
    pass tags "$server_image and $web_image exist in the registry"
  else
    fail tags "not found in the registry (not pushed yet, or no read access): ${missing[*]}"
  fi
fi

if has health; then
  if [ -z "$health_url" ]; then
    fail health "no --health-url given"
  else
    ok=false
    for ((i = 1; i <= retries; i++)); do
      if curl -fsS --max-time 10 -o /dev/null "$health_url" 2>/dev/null; then ok=true; break; fi
      [ "$i" -lt "$retries" ] && sleep 5
    done
    if $ok; then pass health "$health_url answers"; else fail health "$health_url does not answer 2xx after $retries attempt(s)"; fi
  fi
fi

if [ ${#failed[@]} -gt 0 ]; then
  echo "PRE-FLIGHT FAILED: ${failed[*]}. Nothing was changed on the host."
  exit 1
fi
echo "PRE-FLIGHT OK: $checks"
