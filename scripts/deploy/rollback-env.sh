#!/usr/bin/env bash
# Manually roll one environment back to the tag recorded before the last
# deploy. Used by the GitHub Actions rollback job and by operators.
#
# Usage: rollback-env.sh <prod|staging>

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=lib.sh
source "${SCRIPT_DIR}/lib.sh"

TARGET="${1:-}"
case "${TARGET}" in
    prod) DIR="${PROD_DIR}" ;;
    staging) DIR="${STAGING_DIR}" ;;
    *) die "Usage: $0 <prod|staging>" ;;
esac

PREVIOUS="$(previous_tag "${DIR}")"
[[ -n "${PREVIOUS}" ]] || die "No ${DIR}/.deploy.previous tag found; nothing to roll back to."

log "Rolling ${TARGET} back to ${PREVIOUS}"
exec "${SCRIPT_DIR}/deploy-env.sh" "${TARGET}" "${PREVIOUS}" --skip-backup
