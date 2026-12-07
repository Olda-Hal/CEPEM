#!/usr/bin/env bash
# Remove old dangling/unused Docker images on the server. Running containers
# and recently used rollback images are kept.

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=lib.sh
source "${SCRIPT_DIR}/lib.sh"

LOG_CONTEXT="prune"

log "Pruning unused images older than 14 days"
docker image prune -af --filter "until=336h" || true

log "Pruning build cache older than 7 days"
docker builder prune -af --filter "until=168h" || true

# Keep the largest disk consumers visible in the deploy log.
log "Docker disk usage after prune:"
docker system df || true
