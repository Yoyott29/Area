#!/usr/bin/env bash
# Rollback, one command, on the host:
#
#   bash deploy/rollback.sh                 # back to the release that ran before the current one
#   bash deploy/rollback.sh <tag>           # to a given tag, e.g. main-1a2b3c4
#   bash deploy/rollback.sh --dry-run       # print what would run
#
# It is the same procedure as a deployment (deploy/deploy.sh), pointed at an older tag: the images
# of every release stay in the registry under their immutable tag, so nothing is rebuilt. The
# database is not touched. The tags that ran here, newest last, are in .deploy-state/history.
set -euo pipefail

root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
state=${AREA_DEPLOY_STATE:-$root/.deploy-state}

tag=""
pass=()
while [ $# -gt 0 ]; do
  case "$1" in
    --dry-run) pass+=(--dry-run) ;;
    --state-dir) state=${2:-}; shift ;;
    -*) echo "rollback.sh: unknown argument: $1" >&2; exit 2 ;;
    *) tag=$1 ;;
  esac
  shift
done

if [ -z "$tag" ]; then
  [ -r "$state/current" ] && [ -r "$state/history" ] || { echo "rollback.sh: no deployment is recorded on this host, so there is nothing to go back to. Name a tag." >&2; exit 2; }
  current=$(cat "$state/current")
  # Most recent entry that is not the release running now
  tag=$(awk '{print $2}' "$state/history" | tac | awk -v current="$current" '$1 != current { print; exit }')
  [ -n "$tag" ] || { echo "rollback.sh: $current is the only release this host has run. Name a tag." >&2; exit 2; }
  echo "rollback.sh: $current -> $tag"
fi

# --no-auto-rollback: if the older release does not come up, do not bounce back to the broken one
exec bash "$root/deploy/deploy.sh" --tag "$tag" --state-dir "$state" --no-auto-rollback ${pass[@]+"${pass[@]}"}
