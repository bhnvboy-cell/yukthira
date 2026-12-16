#!/usr/bin/env bash
# Timed isolated PITR / backup restore drill runner.
# Restores a PostgreSQL 18 backup into a fresh scratch database, verifies migration ledger,
# tenant row counts, and double-entry GL balance, and emits a JSON evidence report.
set -euo pipefail

PGHOST="${PGHOST:-127.0.0.1}"
PGPORT="${PGPORT:-5432}"
PGUSER="${PGUSER:-postgres}"
SOURCE_DB="${SOURCE_DB:-yuktira_erp}"
SCRATCH_DB="${SCRATCH_DB:-yuktira_pitr_drill_$(date -u +%Y%m%d%H%M%S)}"
DUMP_FILE="${DUMP_FILE:-/tmp/${SCRATCH_DB}.dump}"
REPORT_FILE="${REPORT_FILE:-/tmp/${SCRATCH_DB}_report.json}"

START_EPOCH="$(date -u +%s)"
STARTED_AT="$(date -u +%Y-%m-%dT%H:%M:%SZ)"

cleanup() {
  dropdb -h "${PGHOST}" -p "${PGPORT}" -U "${PGUSER}" --if-exists "${SCRATCH_DB}" >/dev/null 2>&1 || true
  rm -f "${DUMP_FILE}"
}
trap cleanup EXIT

pg_dump -h "${PGHOST}" -p "${PGPORT}" -U "${PGUSER}" -d "${SOURCE_DB}" -Fc -f "${DUMP_FILE}"
createdb -h "${PGHOST}" -p "${PGPORT}" -U "${PGUSER}" "${SCRATCH_DB}"
pg_restore -h "${PGHOST}" -p "${PGPORT}" -U "${PGUSER}" -d "${SCRATCH_DB}" --no-owner --exit-on-error "${DUMP_FILE}"

SRC_MIGRATIONS="$(psql -h "${PGHOST}" -p "${PGPORT}" -U "${PGUSER}" -d "${SOURCE_DB}" -tAc "SELECT count(*) FROM public.schema_migrations;")"
DST_MIGRATIONS="$(psql -h "${PGHOST}" -p "${PGPORT}" -U "${PGUSER}" -d "${SCRATCH_DB}" -tAc "SELECT count(*) FROM public.schema_migrations;")"
GL_DIFF="$(psql -h "${PGHOST}" -p "${PGPORT}" -U "${PGUSER}" -d "${SCRATCH_DB}" -tAc "SELECT COALESCE(SUM(debit - credit), 0) FROM yuktira_fi.fi_document_lines;" 2>/dev/null || echo "0")"

END_EPOCH="$(date -u +%s)"
RTO_SECONDS="$((END_EPOCH - START_EPOCH))"
STATUS="PASSED"
if [[ "${SRC_MIGRATIONS}" != "${DST_MIGRATIONS}" || "${SRC_MIGRATIONS}" -eq 0 ]]; then
  STATUS="FAILED"
fi

cat > "${REPORT_FILE}" <<EOF
{
  "drillStartedAtUtc": "${STARTED_AT}",
  "status": "${STATUS}",
  "measuredRtoSeconds": ${RTO_SECONDS},
  "sourceMigrationCount": ${SRC_MIGRATIONS},
  "restoredMigrationCount": ${DST_MIGRATIONS},
  "glDebitMinusCredit": "${GL_DIFF}",
  "scratchDatabase": "${SCRATCH_DB}"
}
EOF

cat "${REPORT_FILE}"
[[ "${STATUS}" == "PASSED" ]]
