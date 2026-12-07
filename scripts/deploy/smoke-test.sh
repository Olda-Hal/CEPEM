#!/usr/bin/env bash
# Local smoke test after a deploy. Runs on the server and only touches
# loopback ports, so it works before nginx/Let's Encrypt is involved.
#
# Usage: smoke-test.sh <prod|staging> [expected-image-tag]

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=lib.sh
source "${SCRIPT_DIR}/lib.sh"

TARGET="${1:-}"
EXPECTED_TAG="${2:-}"

case "${TARGET}" in
    prod)
        FRONTEND_URL="http://127.0.0.1:3000/"
        HEALTHCARE_URL="http://127.0.0.1:5000/health"
        DATABASE_URL="http://127.0.0.1:5001/api/health"
        ;;
    staging)
        FRONTEND_URL="http://127.0.0.1:3100/"
        HEALTHCARE_URL="http://127.0.0.1:5100/health"
        DATABASE_URL="http://127.0.0.1:5101/api/health"
        ;;
    website-prod)
        FRONTEND_URL="http://127.0.0.1:3011/"
        HEALTHCARE_URL=""
        DATABASE_URL="http://127.0.0.1:8001/health"
        ;;
    website-staging)
        FRONTEND_URL="http://127.0.0.1:3111/"
        HEALTHCARE_URL=""
        DATABASE_URL="http://127.0.0.1:8101/health"
        ;;
    *)
        die "Usage: $0 <prod|staging|website-prod|website-staging> [expected-tag]"
        ;;
esac

LOG_CONTEXT="smoke-${TARGET}"

wait_http "frontend" "${FRONTEND_URL}" 180
if [[ -n "${HEALTHCARE_URL}" ]]; then
    wait_http "healthcare-api" "${HEALTHCARE_URL}" 180
fi
wait_http "database-api/backend" "${DATABASE_URL}" 180

if [[ -n "${EXPECTED_TAG}" ]]; then
    actual="$(curl -fsS --max-time 10 "${FRONTEND_URL}build_number.txt" 2>/dev/null | tr -d '\r\n' || true)"
    if [[ "${actual}" != "${EXPECTED_TAG}" ]]; then
        log "FAILED: frontend build_number.txt is '${actual}', expected '${EXPECTED_TAG}'"
        exit 1
    fi
    log "OK: frontend build number matches ${EXPECTED_TAG}"
fi

log "Smoke test passed for ${TARGET}"
