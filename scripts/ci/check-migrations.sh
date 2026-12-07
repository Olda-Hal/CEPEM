#!/usr/bin/env bash
# Fail a pull request when it adds a destructive EF Core migration without an
# explicit `allow-destructive-migration` label.
#
# Usage: BASE_REF=origin/main check-migrations.sh
#
# Destructive migrations can leave an application rollback impossible, so they
# get a human decision. On pushes to main the check is skipped by the workflow
# (the decision was already made in the PR).

set -euo pipefail

BASE_REF="${BASE_REF:-origin/main}"
ALLOW="${ALLOW_DESTRUCTIVE_MIGRATION:-false}"

if ! git rev-parse --verify "${BASE_REF}" >/dev/null 2>&1; then
    echo "Base ref ${BASE_REF} is not available; skipping migration check."
    exit 0
fi

mapfile -t changed < <(
    git diff --name-only "${BASE_REF}...HEAD" -- \
        'backend/DatabaseAPI/Migrations/*.cs' \
        | grep -vE 'Designer\.cs$|ModelSnapshot\.cs$' || true
)

if (( ${#changed[@]} == 0 )); then
    echo "No new EF Core migrations in this change."
    exit 0
fi

echo "Checking ${#changed[@]} migration file(s) for destructive operations:"
printf '  %s\n' "${changed[@]}"

pattern='migrationBuilder\.(DropTable|DropColumn|DropForeignKey|DropIndex|DropUniqueConstraint|DropPrimaryKey|DropSchema|RenameTable|RenameColumn)|DROP[[:space:]]+(TABLE|COLUMN|DATABASE)'
findings="$(grep -nE "${pattern}" "${changed[@]}" || true)"

if [[ -z "${findings}" ]]; then
    echo "No destructive operations detected."
    exit 0
fi

echo
echo "Destructive migration operations detected:"
echo "${findings}"
echo

if [[ "${ALLOW}" == "true" ]]; then
    echo "ALLOW_DESTRUCTIVE_MIGRATION=true — allowing this change."
    exit 0
fi

cat <<'MSG'
Refusing to merge a destructive migration without review.

If the change is intentional:
  1. add the `allow-destructive-migration` label to the pull request,
  2. make sure a pre-deploy database backup exists and the rollback plan is
     documented in the PR (an image rollback cannot undo applied migrations).

The label is never required on a direct push to main, because the PR review
already happened.
MSG
exit 1
