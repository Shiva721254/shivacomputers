#!/bin/sh
# Daily logical backup with the read-only sdm_backup role; keeps KEEP_DAYS days. Restore: see HOME-SERVER-RUNBOOK.md.
set -eu
while true; do
  stamp=$(date -u +%Y%m%d-%H%M%S)
  pg_dump --format=custom --no-owner --file="/backups/sdm-$stamp.dump.partial" && mv "/backups/sdm-$stamp.dump.partial" "/backups/sdm-$stamp.dump"
  find /backups -name 'sdm-*.dump' -mtime +"$KEEP_DAYS" -delete
  sleep 86400
done
