#!/usr/bin/env bash
# Dump the production application database before a deploy.
#
# Usage: pre-deploy-backup.sh <image-tag>
#
# A schema migration can make an image rollback unsafe. This backup is the
# escape hatch; it is written unencrypted but mode 0600 on the server disk.

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=lib.sh
source "${SCRIPT_DIR}/lib.sh"

TAG="${1:-unknown}"
LOG_CONTEXT="pre-deploy-backup"

require_file "${PROD_DIR}/.env"
MYSQL_CONTAINER="${MYSQL_CONTAINER:-cepem_mysql}"
MYSQL_DATABASE="$(env_value "${PROD_DIR}/.env" MYSQL_DATABASE)"
MYSQL_ROOT_PASSWORD="$(env_value "${PROD_DIR}/.env" MYSQL_ROOT_PASSWORD)"
[[ -n "${MYSQL_DATABASE}" && -n "${MYSQL_ROOT_PASSWORD}" ]] || die "MYSQL_DATABASE/MYSQL_ROOT_PASSWORD missing in ${PROD_DIR}/.env"

docker ps --format '{{.Names}}' | grep -qx "${MYSQL_CONTAINER}" \
    || die "MySQL container ${MYSQL_CONTAINER} is not running; cannot create a pre-deploy backup."

backup_root="${BACKUP_DIR}/pre-deploy"
mkdir -p "${backup_root}"
timestamp="$(date '+%Y%m%d_%H%M%S')"
dump="${backup_root}/${timestamp}_${TAG}.sql.gz"

log "Dumping ${MYSQL_DATABASE} to ${dump}"
docker exec "${MYSQL_CONTAINER}" sh -c \
    'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mysqldump -uroot --single-transaction --routines --events --triggers --set-gtid-purged=OFF "$MYSQL_DATABASE"' \
    | gzip -9 > "${dump}"
chmod 600 "${dump}"

gzip -t "${dump}" || die "Pre-deploy dump failed integrity check: ${dump}"
log "Pre-deploy backup created: ${dump} ($(du -h "${dump}" | cut -f1))"

# Keep the ten newest pre-deploy dumps.
find "${backup_root}" -maxdepth 1 -type f -name '*.sql.gz' -printf '%T@ %p\n' \
    | sort -rn | tail -n +11 | cut -d' ' -f2- | xargs -r rm -f
