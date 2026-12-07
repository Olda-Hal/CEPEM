#!/usr/bin/env bash
# Smoke test a public HTTPS endpoint from the GitHub runner.
#
# Usage: public-smoke.sh <base-url> [expected-image-tag]
#
# Checks the SPA, the proxied API health endpoint and (when an expected tag is
# given) the build_number.txt written into the frontend image.

set -euo pipefail

BASE_URL="${1:-}"
EXPECTED_TAG="${2:-}"
EXTRA_PATH="${3:-}"
[[ -n "${BASE_URL}" ]] || { echo "Usage: $0 <base-url> [expected-tag] [extra-path]" >&2; exit 2; }
BASE_URL="${BASE_URL%/}"

fetch() {
    curl -fsS --max-time 20 --retry 12 --retry-delay 5 --retry-all-errors "$1"
}

echo "Smoke testing ${BASE_URL}"
fetch "${BASE_URL}/" >/dev/null
echo "OK: ${BASE_URL}/"
fetch "${BASE_URL}/health" >/dev/null
echo "OK: ${BASE_URL}/health"

if [[ -n "${EXTRA_PATH}" ]]; then
    fetch "${BASE_URL}${EXTRA_PATH}" >/dev/null
    echo "OK: ${BASE_URL}${EXTRA_PATH}"
fi

if [[ -n "${EXPECTED_TAG}" ]]; then
    actual="$(fetch "${BASE_URL}/build_number.txt" | tr -d '\r\n')"
    if [[ "${actual}" != "${EXPECTED_TAG}" ]]; then
        echo "FAILED: build_number.txt is '${actual}', expected '${EXPECTED_TAG}'" >&2
        exit 1
    fi
    echo "OK: build number ${EXPECTED_TAG}"
fi
