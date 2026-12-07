#!/usr/bin/env bash
# Roll the website back to the tag recorded before the last deploy.
#
# Usage: rollback-website-env.sh <prod|staging>

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=lib.sh
source "${SCRIPT_DIR}/lib.sh"

TARGET="${1:-}"
case "${TARGET}" in
    prod) DIR="${WEBSITE_DIR}" ;;
    staging) DIR="${WEBSITE_STAGING_DIR}" ;;
    *) die "Usage: $0 <prod|staging>" ;;
esac

PREVIOUS="$(previous_tag "${DIR}")"
[[ -n "${PREVIOUS}" ]] || die "No ${DIR}/.deploy.previous tag found; nothing to roll back to."

log "Rolling website ${TARGET} back to ${PREVIOUS}"
exec "${SCRIPT_DIR}/deploy-website-env.sh" "${TARGET}" "${PREVIOUS}"
