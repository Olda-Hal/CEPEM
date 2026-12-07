#!/usr/bin/env bash
# Shared helpers for the server-side deploy scripts.
# This file is sourced; it must not be executed directly.

set -euo pipefail

CEPEM_ROOT="${CEPEM_ROOT:-/opt/cepem}"
PROD_DIR="${PROD_DIR:-${CEPEM_ROOT}/prod}"
STAGING_DIR="${STAGING_DIR:-${CEPEM_ROOT}/staging}"
WEBSITE_DIR="${WEBSITE_DIR:-${CEPEM_ROOT}/website}"
WEBSITE_STAGING_DIR="${WEBSITE_STAGING_DIR:-${CEPEM_ROOT}/website-staging}"
BACKUP_DIR="${BACKUP_DIR:-${CEPEM_ROOT}/backups}"
LOG_DIR="${LOG_DIR:-${CEPEM_ROOT}/logs}"
GHCR_USER="${GHCR_USER:-Olda-Hal}"
GHCR_TOKEN_FILE="${GHCR_TOKEN_FILE:-${CEPEM_ROOT}/.ghcr_token}"

mkdir -p "${LOG_DIR}" "${BACKUP_DIR}"

log() {
    printf '%s [%s] %s\n' "$(date -Is)" "${LOG_CONTEXT:-deploy}" "$*" | tee -a "${LOG_DIR}/deploy.log"
}

die() {
    log "ERROR: $*"
    exit 1
}

require_file() {
    [[ -f "$1" ]] || die "Required file is missing: $1"
}

# Read a KEY=VALUE line from a .env file without sourcing it. Passwords often
# contain characters that are unsafe for `source`.
env_value() {
    local file="$1" key="$2" line
    line="$(grep -E "^[[:space:]]*${key}=" "${file}" | tail -n 1 || true)"
    [[ -n "${line}" ]] || return 1
    printf '%s' "${line#*=}" | sed -e 's/^"//' -e 's/"$//'
}

env_value_or() {
    local file="$1" key="$2" fallback="$3"
    env_value "${file}" "${key}" || printf '%s' "${fallback}"
}

compose_app() {
    local dir="$1" file="$2" project="$3"
    shift 3
    docker compose \
        --project-name "${project}" \
        --project-directory "${dir}" \
        --env-file "${dir}/.env" \
        --env-file "${dir}/.deploy.env" \
        -f "${dir}/${file}" \
        "$@"
}

compose_website() {
    local dir="$1" file="$2" project="$3"
    shift 3
    docker compose \
        --project-name "${project}" \
        --project-directory "${dir}" \
        --env-file "${dir}/.env" \
        --env-file "${dir}/.deploy.env" \
        -f "${dir}/${file}" \
        "$@"
}

current_tag() {
    local dir="$1"
    env_value "${dir}/.deploy.env" IMAGE_TAG || true
}

write_tag() {
    local dir="$1" tag="$2"
    printf 'IMAGE_TAG=%s\n' "${tag}" > "${dir}/.deploy.env"
    chmod 600 "${dir}/.deploy.env"
}

write_previous_tag() {
    local dir="$1" tag="$2"
    printf 'IMAGE_TAG=%s\n' "${tag}" > "${dir}/.deploy.previous"
    chmod 600 "${dir}/.deploy.previous"
}

previous_tag() {
    local dir="$1"
    env_value "${dir}/.deploy.previous" IMAGE_TAG || true
}

ghcr_login() {
    require_file "${GHCR_TOKEN_FILE}"
    local token
    token="$(tr -d '\r\n' < "${GHCR_TOKEN_FILE}")"
    [[ -n "${token}" ]] || die "GHCR token file is empty: ${GHCR_TOKEN_FILE}"
    printf '%s' "${token}" | docker login ghcr.io --username "${GHCR_USER}" --password-stdin >/dev/null
}

# wait_http <label> <url> [timeout_seconds]
wait_http() {
    local label="$1" url="$2" timeout="${3:-180}" elapsed=0
    while (( elapsed < timeout )); do
        if curl -fsS --max-time 10 "${url}" >/dev/null 2>&1; then
            log "OK: ${label} (${url})"
            return 0
        fi
        sleep 5
        elapsed=$(( elapsed + 5 ))
    done
    log "FAILED: ${label} did not become healthy at ${url} within ${timeout}s"
    return 1
}

container_logs() {
    local dir="$1" file="$2" project="$3"
    compose_app "${dir}" "${file}" "${project}" logs --tail=80 || true
}
