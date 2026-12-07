#!/usr/bin/env bash
# Rebuild the staging database from a production dump.
#
# Flow:
#   1. dump the production database (--single-transaction, no prod downtime)
#   2. stop staging application containers
#   3. drop/recreate the staging database and restore the dump
#   4. rsync production uploads (photos/documents)
#   5. start staging DatabaseAPI first so it applies development-branch
#      EF Core migrations on top of the production schema
#   6. start the rest and run the staging smoke test
#
# Scheduling is installed by Ansible (weekly, Sunday 00:15) and the same
# script is callable manually from GitHub Actions.

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=lib.sh
source "${SCRIPT_DIR}/lib.sh"

LOG_CONTEXT="staging-refresh"

PROD_CONTAINER="${PROD_CONTAINER:-cepem_mysql}"
STAGING_CONTAINER="${STAGING_CONTAINER:-cepem_mysql_staging}"
PROD_COMPOSE="docker-compose.prod.yml"
STAGING_COMPOSE="docker-compose.staging.yml"

require_file "${PROD_DIR}/.env"
require_file "${STAGING_DIR}/.env"
require_file "${PROD_DIR}/${PROD_COMPOSE}"
require_file "${STAGING_DIR}/${STAGING_COMPOSE}"
command -v rsync >/dev/null 2>&1 || die "rsync is required for upload synchronisation."

PROD_DB="$(env_value "${PROD_DIR}/.env" MYSQL_DATABASE)"
STAGING_DB="$(env_value "${STAGING_DIR}/.env" MYSQL_DATABASE)"
[[ -n "${PROD_DB}" && -n "${STAGING_DB}" ]] || die "MYSQL_DATABASE missing in prod or staging .env"
[[ "${PROD_DB}" != "${STAGING_DB}" ]] || die "Refusing to refresh: prod and staging use the same database name."

# Belt-and-braces guard: never let a relative or symlinked bind mount point
# staging at the production upload tree.
PROD_DATA="$(realpath -m "${PROD_DIR}/data")"
STAGING_DATA="$(realpath -m "${STAGING_DIR}/data")"
[[ "${PROD_DATA}" == "${PROD_DIR}/data" ]] || die "Unexpected production data path: ${PROD_DATA}"
[[ "${STAGING_DATA}" == "${STAGING_DIR}/data" ]] || die "Unexpected staging data path: ${STAGING_DATA}"
[[ "${PROD_DATA}" != "${STAGING_DATA}" ]] || die "Production and staging share the same upload directory."

for container in "${PROD_CONTAINER}" "${STAGING_CONTAINER}"; do
    docker ps --format '{{.Names}}' | grep -qx "${container}" \
        || die "Container ${container} is not running."
done

# One refresh at a time.
exec 9>"${CEPEM_ROOT}/.staging-refresh.lock"
if ! flock -n 9; then
    die "Another staging refresh is already running."
fi

dump_root="${BACKUP_DIR}/staging"
mkdir -p "${dump_root}"
timestamp="$(date '+%Y%m%d_%H%M%S')"
dump="${dump_root}/prod_${timestamp}.sql.gz"

log "Dumping production database ${PROD_DB}"
docker exec "${PROD_CONTAINER}" sh -c \
    'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mysqldump -uroot --single-transaction --quick --hex-blob --no-tablespaces --skip-events --routines --triggers --set-gtid-purged=OFF "$MYSQL_DATABASE"' \
    | gzip -9 > "${dump}"
chmod 600 "${dump}"
gzip -t "${dump}" || die "Production dump failed integrity check: ${dump}"
log "Dump ready: ${dump} ($(du -h "${dump}" | cut -f1))"

log "Stopping staging application containers"
compose_app "${STAGING_DIR}" "${STAGING_COMPOSE}" "cepem-staging" \
    stop frontend healthcare-api database-api || true

log "Recreating staging database ${STAGING_DB}"
docker exec "${STAGING_CONTAINER}" sh -c \
    'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mysql -uroot -e "DROP DATABASE IF EXISTS \`$MYSQL_DATABASE\`; CREATE DATABASE \`$MYSQL_DATABASE\` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;"'

log "Restoring production dump into staging"
gunzip -c "${dump}" | docker exec -i "${STAGING_CONTAINER}" sh -c \
    'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mysql -uroot "$MYSQL_DATABASE"'

# Rows/triggers from production reference the same user name. Re-assert the
# grant in case the database was recreated from scratch.
docker exec "${STAGING_CONTAINER}" sh -c \
    'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mysql -uroot -e "CREATE USER IF NOT EXISTS \"$MYSQL_USER\"@\"%\" IDENTIFIED BY \"$MYSQL_PASSWORD\"; GRANT ALL PRIVILEGES ON \`$MYSQL_DATABASE\`.* TO \"$MYSQL_USER\"@\"%\"; FLUSH PRIVILEGES;"'

log "Synchronising production uploads into staging"
mkdir -p "${STAGING_DIR}/data/patient-photos" "${STAGING_DIR}/data/patient-documents"
rsync -a --delete --numeric-ids "${PROD_DIR}/data/patient-photos/" "${STAGING_DIR}/data/patient-photos/"
rsync -a --delete --numeric-ids "${PROD_DIR}/data/patient-documents/" "${STAGING_DIR}/data/patient-documents/"

# Start DatabaseAPI first: it applies pending development migrations and seeds.
log "Starting staging DatabaseAPI (applying development migrations)"
compose_app "${STAGING_DIR}" "${STAGING_COMPOSE}" "cepem-staging" up -d database-api
if ! wait_http "staging database-api" "http://127.0.0.1:5101/api/health" 900; then
    container_logs "${STAGING_DIR}" "${STAGING_COMPOSE}" "cepem-staging"
    die "Staging DatabaseAPI did not become healthy. A development migration probably failed on production data."
fi

log "Starting the rest of the staging stack"
compose_app "${STAGING_DIR}" "${STAGING_COMPOSE}" "cepem-staging" \
    up -d --remove-orphans --wait --wait-timeout 900

TAG="$(current_tag "${STAGING_DIR}")"
if [[ -n "${TAG}" ]]; then
    "${SCRIPT_DIR}/smoke-test.sh" staging "${TAG}"
else
    "${SCRIPT_DIR}/smoke-test.sh" staging
fi

# Keep the two newest staging dumps.
find "${dump_root}" -maxdepth 1 -type f -name '*.sql.gz' -printf '%T@ %p\n' \
    | sort -rn | tail -n +3 | cut -d' ' -f2- | xargs -r rm -f

log "Staging refresh completed successfully"
