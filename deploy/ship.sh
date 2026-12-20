#!/usr/bin/env bash
# Runner side of a deployment: copies the compose files and the deploy/ scripts to the host over
# SSH, then runs deploy/deploy.sh there. The only access it needs is one unprivileged SSH user that
# can use Docker. Nothing is installed on the host and no secret is sent to it: the host keeps its
# own .env and its own registry login.
#
#   bash deploy/ship.sh --tag <tag> [--prefix <registry/namespace>] [--dry-run]
#
# Environment:
#   DEPLOY_HOST         address of the host
#   DEPLOY_USER         unprivileged user on the host
#   DEPLOY_SSH_KEY      private key of that user (the content, not a path)
#   DEPLOY_KNOWN_HOSTS  the host's public key line(s), as "ssh-keyscan" prints them. The connection
#                       is refused if the host presents anything else, so there is no trust on
#                       first use.
#   DEPLOY_DIR          directory on the host, relative to the user's home, default "area"
#   AREA_IMAGE_PREFIX   registry and namespace of the images (or --prefix)
#
# --dry-run prints the commands, with placeholders for the secrets, and runs none of them.
set -euo pipefail

tag=""
dry_run=false
while [ $# -gt 0 ]; do
  case "$1" in
    --tag) tag=${2:-}; shift ;;
    --dry-run) dry_run=true ;;
    --prefix) AREA_IMAGE_PREFIX=${2:-}; shift ;;
    *) echo "ship.sh: unknown argument: $1" >&2; exit 2 ;;
  esac
  shift
done

die() { echo "ship.sh: $*" >&2; exit 2; }

dir=${DEPLOY_DIR:-area}
[[ "$tag" =~ ^[A-Za-z0-9_][A-Za-z0-9_.-]{0,127}$ ]] || die "--tag is missing or is not a valid image tag: '$tag'"
[[ "$dir" =~ ^[A-Za-z0-9_][A-Za-z0-9_./-]*$ ]] || die "DEPLOY_DIR is not a plain relative path: $dir"
prefix=${AREA_IMAGE_PREFIX:-}
prefix=${prefix,,}   # deploy/images.sh pushed the images under the lower-cased prefix
[[ "$prefix" =~ ^[a-z0-9][a-z0-9._:/-]*$ ]] || die "set AREA_IMAGE_PREFIX or --prefix (lower case registry path)"

# The three values above are restricted to characters the remote shell does not interpret, so they
# can be placed in the remote command as they are.
remote_prepare="mkdir -p $dir && tar -xzf - -C $dir"
remote_deploy="cd $dir && AREA_IMAGE_PREFIX=$prefix bash deploy/deploy.sh --tag $tag"

root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
cd "$root"

if $dry_run; then
  target='<deploy-user>@<deploy-host>'
  ssh_options=(-i '<private key file>' -o BatchMode=yes -o IdentitiesOnly=yes -o StrictHostKeyChecking=yes -o 'UserKnownHostsFile=<known_hosts file>')
  echo "+ write the DEPLOY_SSH_KEY secret to <private key file> (mode 600) and DEPLOY_KNOWN_HOSTS to <known_hosts file>, in a temporary directory removed on exit"
  echo "+ tar -czf - docker-compose.yml deploy | ssh ${ssh_options[*]} $target '$remote_prepare'"
  echo "+ ssh ${ssh_options[*]} $target '$remote_deploy'"
  exit 0
fi

: "${DEPLOY_HOST:?ship.sh: set DEPLOY_HOST}"
: "${DEPLOY_USER:?ship.sh: set DEPLOY_USER}"
: "${DEPLOY_SSH_KEY:?ship.sh: set DEPLOY_SSH_KEY}"
: "${DEPLOY_KNOWN_HOSTS:?ship.sh: set DEPLOY_KNOWN_HOSTS}"
[[ "$DEPLOY_HOST" =~ ^[A-Za-z0-9._:-]+$ ]] || die "DEPLOY_HOST has characters that are not part of an address"
[[ "$DEPLOY_USER" =~ ^[a-z_][a-z0-9_-]*$ ]] || die "DEPLOY_USER is not a plain user name"

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
umask 077
printf '%s\n' "$DEPLOY_SSH_KEY" >"$work/key"
printf '%s\n' "$DEPLOY_KNOWN_HOSTS" >"$work/known_hosts"
chmod 600 "$work/key"

target="$DEPLOY_USER@$DEPLOY_HOST"
ssh_options=(-i "$work/key" -o BatchMode=yes -o IdentitiesOnly=yes -o StrictHostKeyChecking=yes -o "UserKnownHostsFile=$work/known_hosts")

# shellcheck disable=SC2029  # expanded here on purpose: both commands were built from validated values
tar -czf - docker-compose.yml deploy | ssh "${ssh_options[@]}" "$target" "$remote_prepare"
# shellcheck disable=SC2029
ssh "${ssh_options[@]}" "$target" "$remote_deploy"
