#!/usr/bin/env bash
# Standalone Bash equivalent for reproducing SC-WEB-RELEASE-001 R04 Linux verification
# on Linux or macOS hosts with Docker. Zero host bind-mount POSIX artifacts: uses a
# dedicated Docker-managed Linux volume, unprivileged uid=33 (www-data), and --network=none.
#
# Usage:
#   ./verify_linux_matrix.sh /path/to/extracted/candidate/source /path/to/output-dir

set -euo pipefail

if [ "$#" -ne 2 ]; then
  echo "Usage: $0 <candidate-source-dir> <output-dir>" >&2
  exit 2
fi

SRC_DIR="$1"
OUT_DIR="$2"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROBE_FILE="$SCRIPT_DIR/posix_security_probe.php"
COMPOSER_IMAGE="composer@sha256:5190d9b445add2fa26090108273cb1ef1e1af98175201c737b85b3c4f90fbf7c"
PREFIX="sc-r04-sh"

declare -A IMAGES=(
  ["8.2"]="php@sha256:82eed64c00d19d2903de7f2ee86d37a9e960d4870947dc16c2f555594f472cbd"
  ["8.3"]="php@sha256:a59cecda6bd7ba9b117d3f1047963fdd6e04f8a87012401831ef3caf44324f9a"
  ["8.5"]="php@sha256:e33c9c494e41d56e18c4e9609b98dbdeac68682916cd7d2917582492a6e15618"
)

mkdir -p "$OUT_DIR"

for VER in 8.2 8.3 8.5; do
  TAG="${VER//./}"
  DIGEST="${IMAGES[$VER]}"
  VOL="${PREFIX}-vol-${TAG}"
  echo "=== Verifying PHP ${VER} (${DIGEST}) ==="

  docker volume rm -f "$VOL" >/dev/null 2>&1 || true
  docker volume create "$VOL" >/dev/null

  cleanup_vol() { docker volume rm -f "$VOL" >/dev/null 2>&1 || true; }
  trap cleanup_vol EXIT

  tar -C "$SRC_DIR" --exclude='./vendor' --exclude='./.git' --exclude='./storage' -cf - . \
    | docker run --rm -i -v "${VOL}:/work" "$DIGEST" \
      bash -lc 'set -e; mkdir -p /work/app /work/out /work/composer-cache; tar -xf - -C /work/app; chown -R 33:33 /work'

  docker run --rm -i -v "${VOL}:/work" "$DIGEST" \
    bash -lc 'cat > /work/posix_probe.php && chown 33:33 /work/posix_probe.php' < "$PROBE_FILE"

  docker run --rm -v "${VOL}:/work" "$COMPOSER_IMAGE" \
    sh -lc 'cp /usr/bin/composer /work/composer && chmod 755 /work/composer'

  docker run --rm -v "${VOL}:/work" "$DIGEST" bash -lc '
    set -e
    apt-get update -qq >/dev/null && apt-get install -y -qq --no-install-recommends unzip >/dev/null
    cd /work/app
    su -s /bin/bash www-data -c "COMPOSER_HOME=/work/composer-cache /work/composer --version"
    su -s /bin/bash www-data -c "COMPOSER_HOME=/work/composer-cache /work/composer install --no-interaction --no-progress --prefer-dist"
    su -s /bin/bash www-data -c "COMPOSER_HOME=/work/composer-cache /work/composer check-platform-reqs --no-interaction"
    mkdir -p /work/storage-phpunit && chown -R 33:33 /work && chmod 700 /work/storage-phpunit
  ' > "${OUT_DIR}/php-${VER}-prep.log" 2>&1

  docker run --rm --network=none --user 33:33 -v "${VOL}:/work" "$DIGEST" bash -lc '
    set -e
    id
    grep -E "^(PRETTY_NAME|VERSION_ID)=" /etc/os-release
    df -T /work /tmp
    php -v
    php -m | tr "\n" " "; echo ""
    cd /work/app
    find config data public shiva-nav src tests translations -name "*.php" -print0 | xargs -0 -n1 php -l >/work/out/lint.log
    wc -l /work/out/lint.log
    APP_ENV=development MAIL_TRANSPORT=file STORAGE_PATH=/work/storage-phpunit vendor/bin/phpunit --log-junit /work/out/junit.xml
    php /work/posix_probe.php > /work/out/posix-probe.json
    cat /work/out/posix-probe.json
  ' > "${OUT_DIR}/php-${VER}-test.log" 2>&1

  docker run --rm --network=none -v "${VOL}:/work:ro" "$DIGEST" cat /work/out/junit.xml > "${OUT_DIR}/junit-php-${VER}.xml"
  docker run --rm --network=none -v "${VOL}:/work:ro" "$DIGEST" cat /work/out/posix-probe.json > "${OUT_DIR}/posix-probe-php-${VER}.json"

  cleanup_vol
  trap - EXIT
done

echo "=== Cleanup verification ==="
docker ps -a --filter "name=${PREFIX}" --format "{{.Names}}"
docker volume ls --filter "name=${PREFIX}" --format "{{.Name}}"
echo "Done. Artifacts written to: ${OUT_DIR}"
