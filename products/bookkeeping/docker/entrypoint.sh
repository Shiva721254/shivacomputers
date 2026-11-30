#!/bin/sh
# Waits for the database, runs pending migrations, then starts Apache.
set -e
tries=0
until php -r 'new PDO(getenv("DB_DSN"), getenv("DB_USER"), getenv("DB_PASSWORD"));' 2>/dev/null; do
  tries=$((tries + 1))
  [ "$tries" -ge 30 ] && echo "Database not reachable." && exit 1
  sleep 2
done
php bin/console.php migrate
exec "$@"
