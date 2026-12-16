#!/usr/bin/env bash
set -euo pipefail
BASE_BACKUP_TAR="${1:?Usage: pitr-restore.sh <base_backup.tar.gz> <wal_archive_dir> <target_timestamp> [data_dir]}"
WAL_ARCHIVE_DIR="${2:?Missing wal_archive_dir}"
TARGET_TIMESTAMP="${3:?Missing target_timestamp (e.g. '2026-12-09 18:00:00 UTC')}"
DATA_DIR="${4:-/var/lib/postgresql/18/recovery}"

mkdir -p "$DATA_DIR"
tar -xzf "$BASE_BACKUP_TAR" -C "$DATA_DIR"
cat > "$DATA_DIR/postgresql.auto.conf" <<EOF
restore_command = 'cp ${WAL_ARCHIVE_DIR}/%f %p'
recovery_target_time = '${TARGET_TIMESTAMP}'
recovery_target_action = 'promote'
EOF
touch "$DATA_DIR/recovery.signal"
echo "PITR prepared in $DATA_DIR for target $TARGET_TIMESTAMP"
