#!/usr/bin/env bash
# Deploy the CEPEM-website stack from immutable GHCR image tags.
#
# Usage: deploy-website-env.sh <prod|staging> <image-tag>
#
# The website has no database of its own and therefore no pre-deploy backup.
# It still records the previous tag and rolls back when health checks fail.

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=lib.sh
source "${SCRIPT_DIR}/lib.sh"

TARGET="${1:-}"
TAG="${2:-}"

[[ -n "${TARGET}" && -n "${TAG}" ]] || die "Usage: $0 <prod|staging> <image-tag>"
[[ "${TAG}" != "latest" ]] || die "Refusing to deploy the mutable 'latest' tag."

case "${TARGET}" in
    prod)
        DIR="${WEBSITE_DIR}"
        COMPOSE_FILE="docker-compose.prod.yml"
        PROJECT="cepem-website-prod"
        SMOKE_TARGET="website-prod"
        ;;
    staging)
        DIR="${WEBSITE_STAGING_DIR}"
        COMPOSE_FILE="docker-compose.staging.yml"
        PROJECT="cepem-website-staging"
        SMOKE_TARGET="website-staging"
        ;;
    *)
        die "Unknown target '${TARGET}'. Use prod or staging."
        ;;
esac

LOG_CONTEXT="deploy-website-${TARGET}"
require_file "${DIR}/.env"
require_file "${DIR}/${COMPOSE_FILE}"
mkdir -p "${DIR}"
touch "${DIR}/.deploy.env"

log "Deploying website ${TARGET} image tag ${TAG}"
ghcr_login

log "Pulling website images for ${TAG}"
IMAGE_TAG="${TAG}" compose_website "${DIR}" "${COMPOSE_FILE}" "${PROJECT}" pull

PREVIOUS="$(current_tag "${DIR}")"
if [[ -n "${PREVIOUS}" && "${PREVIOUS}" != "${TAG}" ]]; then
    write_previous_tag "${DIR}" "${PREVIOUS}"
fi

write_tag "${DIR}" "${TAG}"

rollback() {
    local reason="$1" previous
    previous="$(previous_tag "${DIR}")"
    log "WEBSITE DEPLOY FAILED (${reason})"
    container_logs "${DIR}" "${COMPOSE_FILE}" "${PROJECT}"
    if [[ -z "${previous}" || "${previous}" == "${TAG}" ]]; then
        die "No previous website image tag is available for an automatic rollback."
    fi
    log "Rolling website back to ${previous}"
    write_tag "${DIR}" "${previous}"
    IMAGE_TAG="${previous}" compose_website "${DIR}" "${COMPOSE_FILE}" "${PROJECT}" pull
    if compose_website "${DIR}" "${COMPOSE_FILE}" "${PROJECT}" up -d --remove-orphans --wait --wait-timeout 600; then
        if "${SCRIPT_DIR}/smoke-test.sh" "${SMOKE_TARGET}" "${previous}"; then
            die "Website deploy of ${TAG} failed; rolled back to ${previous}."
        fi
    fi
    die "Website deploy of ${TAG} failed and rollback also failed. Manual intervention required."
}

if ! compose_website "${DIR}" "${COMPOSE_FILE}" "${PROJECT}" up -d --remove-orphans --wait --wait-timeout 600; then
    rollback "compose up --wait"
fi

if ! "${SCRIPT_DIR}/smoke-test.sh" "${SMOKE_TARGET}" "${TAG}"; then
    rollback "smoke test"
fi

log "Website deploy of ${TARGET} ${TAG} completed successfully"
