#!/usr/bin/env bash
# Deploy one CEPEM app environment from an immutable GHCR image tag.
#
# Usage: deploy-env.sh <prod|staging> <image-tag> [--skip-backup]
#
# The script is idempotent and performs an automatic rollback when the new
# containers fail to become healthy or the local smoke test fails.

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=lib.sh
source "${SCRIPT_DIR}/lib.sh"

TARGET="${1:-}"
TAG="${2:-}"
SKIP_BACKUP="${3:-}"

[[ -n "${TARGET}" && -n "${TAG}" ]] || die "Usage: $0 <prod|staging> <image-tag> [--skip-backup]"
[[ "${TAG}" != "latest" ]] || die "Refusing to deploy the mutable 'latest' tag; use an immutable sha-<commit> tag."

case "${TARGET}" in
    prod)
        DIR="${PROD_DIR}"
        COMPOSE_FILE="docker-compose.prod.yml"
        PROJECT="cepem-prod"
        BACKUP=true
        ;;
    staging)
        DIR="${STAGING_DIR}"
        COMPOSE_FILE="docker-compose.staging.yml"
        PROJECT="cepem-staging"
        BACKUP=false
        ;;
    *)
        die "Unknown target '${TARGET}'. Use prod or staging."
        ;;
esac

[[ "${SKIP_BACKUP}" == "--skip-backup" ]] && BACKUP=false

LOG_CONTEXT="deploy-${TARGET}"
require_file "${DIR}/.env"
require_file "${DIR}/${COMPOSE_FILE}"
mkdir -p "${DIR}"
touch "${DIR}/.deploy.env"

log "Deploying ${TARGET} image tag ${TAG}"

ghcr_login

# Pull first while the old tag is still recorded. A registry failure must not
# lose the previous tag.
log "Pulling images for ${TAG}"
IMAGE_TAG="${TAG}" compose_app "${DIR}" "${COMPOSE_FILE}" "${PROJECT}" pull

PREVIOUS="$(current_tag "${DIR}")"
if [[ -n "${PREVIOUS}" && "${PREVIOUS}" != "${TAG}" ]]; then
    write_previous_tag "${DIR}" "${PREVIOUS}"
fi

if [[ "${BACKUP}" == "true" ]]; then
    log "Creating a pre-deploy database backup"
    if ! "${SCRIPT_DIR}/pre-deploy-backup.sh" "${TAG}"; then
        die "Pre-deploy backup failed; refusing to deploy."
    fi
fi

write_tag "${DIR}" "${TAG}"

rollback() {
    local reason="$1" previous
    previous="$(previous_tag "${DIR}")"
    log "DEPLOY FAILED (${reason})"
    container_logs "${DIR}" "${COMPOSE_FILE}" "${PROJECT}"
    if [[ -z "${previous}" || "${previous}" == "${TAG}" ]]; then
        die "No previous image tag is available for an automatic rollback."
    fi
    log "Rolling back to ${previous}"
    write_tag "${DIR}" "${previous}"
    IMAGE_TAG="${previous}" compose_app "${DIR}" "${COMPOSE_FILE}" "${PROJECT}" pull
    if compose_app "${DIR}" "${COMPOSE_FILE}" "${PROJECT}" up -d --remove-orphans --wait --wait-timeout 900; then
        if "${SCRIPT_DIR}/smoke-test.sh" "${TARGET}" "${previous}"; then
            die "Deploy of ${TAG} failed; rolled back to ${previous}."
        fi
    fi
    die "Deploy of ${TAG} failed and rollback to ${previous} also failed. Manual intervention required."
}

if ! compose_app "${DIR}" "${COMPOSE_FILE}" "${PROJECT}" up -d --remove-orphans --wait --wait-timeout 900; then
    rollback "compose up --wait"
fi

if ! "${SCRIPT_DIR}/smoke-test.sh" "${TARGET}" "${TAG}"; then
    rollback "smoke test"
fi

log "Deploy of ${TARGET} ${TAG} completed successfully"
