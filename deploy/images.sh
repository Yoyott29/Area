#!/usr/bin/env bash
# Builds, and optionally pushes, the two images a deployment host runs: server and web.
# The build contexts are the ones docker-compose.yml uses (./src/server and ./src/web-client),
# so an image built here and the one "docker compose up --build" builds come from the same Dockerfile.
# The mobile image is not built: it sits behind the "mobile" compose profile and is not part of a
# deployment.
#
#   deploy/images.sh [--dry-run] [--push] [--print-tag] [--print-tags]
#
#   --dry-run     print the commands instead of running them
#   --push        push every tag after the build (needs IMAGE_PREFIX and a prior "docker login")
#   --print-tag   print the immutable release tag and exit
#   --print-tags  print the full image references that a build produces, and exit
#   --ref, --sha, --prefix, --api-url  set the variables below from the command line
#
# Environment:
#   IMAGE_PREFIX    registry and namespace, "<registry>/<namespace>". Empty: images get local names
#                   and cannot be pushed.
#   REF_NAME        branch or tag name being built (GitHub: github.ref_name)
#   COMMIT_SHA      full commit SHA being built (GitHub: github.sha)
#   PUBLIC_API_URL  optional. API address as seen by a browser, baked into the web image at build
#                   time (docker-compose.yml passes the same build argument). Unset: the Dockerfile
#                   default, which only works for a browser on the host itself.
#
# Tags, per image:
#   <ref>-<sha7>  immutable, what a host deploys and what a rollback names, e.g. main-1a2b3c4
#   <ref>         moves with the branch, for people; never deploy it
# There is no "latest": a host running it tells nothing about what it runs.
set -euo pipefail

dry_run=false
push=false
mode=build
while [ $# -gt 0 ]; do
  case "$1" in
    --dry-run) dry_run=true ;;
    --push) push=true ;;
    --print-tag) mode=tag ;;
    --print-tags) mode=tags ;;
    --ref) REF_NAME=${2:-}; shift ;;
    --sha) COMMIT_SHA=${2:-}; shift ;;
    --prefix) IMAGE_PREFIX=${2:-}; shift ;;
    --api-url) PUBLIC_API_URL=${2:-}; shift ;;
    *) echo "images.sh: unknown argument: $1" >&2; exit 2 ;;
  esac
  shift
done

die() { echo "images.sh: $*" >&2; exit 2; }

: "${REF_NAME:?images.sh: set REF_NAME or --ref (branch or tag name)}"
: "${COMMIT_SHA:?images.sh: set COMMIT_SHA or --sha (full commit SHA)}"
[[ "$COMMIT_SHA" =~ ^[0-9a-f]{7,40}$ ]] || die "COMMIT_SHA is not a commit SHA: $COMMIT_SHA"

# A Docker tag allows [A-Za-z0-9_.-], 128 characters, and cannot start with "." or "-".
# A branch such as "feature/login" becomes "feature-login".
ref=$(printf '%s' "$REF_NAME" | sed -e 's#[^A-Za-z0-9_.-]#-#g' -e 's#^[.-]*##' | cut -c1-100)
[ -n "$ref" ] || die "REF_NAME leaves nothing usable as a tag: $REF_NAME"
short=${COMMIT_SHA:0:7}
release_tag="${ref}-${short}"

# Registry references must be lower case; the prefix is lower-cased so that an organisation
# name with capitals does not break the push.
prefix=${IMAGE_PREFIX:-}
prefix=${prefix,,}
prefix=${prefix%/}
if [ -n "$prefix" ]; then
  [[ "$prefix" =~ ^[a-z0-9][a-z0-9._:/-]*$ ]] || die "IMAGE_PREFIX is not a registry path: $prefix"
  server_image="$prefix/area-server"
  web_image="$prefix/area-web"
else
  server_image="area-server"
  web_image="area-web"
fi

case "$mode" in
  tag) echo "$release_tag"; exit 0 ;;
  tags)
    for image in "$server_image" "$web_image"; do
      echo "$image:$release_tag"
      echo "$image:$ref"
    done
    exit 0
    ;;
esac

if $push && [ -z "$prefix" ]; then
  die "--push needs IMAGE_PREFIX: an image without a registry in its name cannot be pushed"
fi

root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
cd "$root"

run() {
  if $dry_run; then
    printf '+'; printf ' %q' "$@"; printf '\n'
  else
    "$@"
  fi
}

build() { # build <image> <context> [extra docker build arguments...]
  local image=$1 context=$2
  shift 2
  run docker build \
    --label "org.opencontainers.image.revision=$COMMIT_SHA" \
    --label "org.opencontainers.image.version=$release_tag" \
    --label "org.opencontainers.image.ref.name=$ref" \
    -t "$image:$release_tag" -t "$image:$ref" \
    "$@" "$context"
  if $push; then
    run docker push "$image:$release_tag"
    run docker push "$image:$ref"
  fi
}

web_args=()
if [ -n "${PUBLIC_API_URL:-}" ]; then
  web_args=(--build-arg "PUBLIC_API_URL=$PUBLIC_API_URL")
fi

build "$server_image" ./src/server
build "$web_image" ./src/web-client ${web_args[@]+"${web_args[@]}"}
