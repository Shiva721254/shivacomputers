#!/usr/bin/env bash
# Shared settings and helpers for the site-* commands. Sourced, never run on its own.
# Layout on the VPS (created by install.sh):
#   /srv/web/src            clone of the repository, checked out at the deployed commit
#   /srv/web/state          tags.env (image tag per site) and <site>.history (newest tag first)
#   /srv/web/config         caddy.env, <site>.env, backup.pass (owner-only, never in Git)
#   /srv/web/caddy/enabled  live hostname files, added by site-go-live
#   /srv/web/<site>/...     data that survives deploys (storage, releases.json, downloads)

set -euo pipefail

readonly WEB_ROOT="${WEB_ROOT:-/srv/web}"
readonly SRC="$WEB_ROOT/src"
# shellcheck disable=SC2034  # used by site-deploy
readonly SOURCES="$WEB_ROOT/sources"
readonly HOSTING="$SRC/sites/vps-hosting"
readonly STATE="$WEB_ROOT/state"
readonly TAGS_FILE="$STATE/tags.env"
# shellcheck disable=SC2034  # used by the site-* commands that source this file
readonly KEEP_IMAGES=5
readonly SITES="main-web assist-site rescue-site"

die() { echo "ERROR: $*" >&2; exit 1; }
say() { echo "==> $*"; }

require_site() {
    local site="${1:-}"
    [[ " $SITES " == *" $site "* ]] || die "unknown site '$site' (choose: $SITES)"
}

# main-web uses PHP 8.5 (STRATO/VPS target); the product sites stay on 8.3.
php_version() { [[ "$1" == "main-web" ]] && echo "8.5" || echo "8.3"; }
# MSMTP_BUILD=0 skips installing msmtp (local tests without a Debian mirror); production never sets it.
with_msmtp() { [[ "$1" == "main-web" && "${MSMTP_BUILD:-1}" == "1" ]] && echo "1" || echo "0"; }
tag_var() { echo "$1" | tr 'a-z-' 'A-Z_' | sed 's/$/_TAG/'; }
live_host() {
    case "$1" in
        main-web) echo "shivacomputers.nl" ;;
        assist-site) echo "assist.shivacomputers.nl" ;;
        rescue-site) echo "rescue.shivacomputers.nl" ;;
    esac
}

compose() {
    local files=(-f "$HOSTING/compose.yml")
    local env_files=(--env-file "$TAGS_FILE" --env-file "$WEB_ROOT/config/caddy.env")
    if [[ -f "$WEB_ROOT/config/boekhouding-edge.enabled" ]]; then
        files+=(-f "$HOSTING/compose.boekhouding.yml")
    fi
    if [[ -f "$WEB_ROOT/config/janaki-preview-edge.enabled" ]]; then
        files+=(-f "$HOSTING/compose.janaki-preview.yml")
        env_files+=(--env-file "$WEB_ROOT/config/janaki-preview.env")
    fi
    if [[ -f "$WEB_ROOT/config/unlock-api.enabled" ]]; then
        files+=(-f "$HOSTING/compose.unlock-api.yml")
        env_files+=(--env-file "$WEB_ROOT/config/unlock-api.env")
    fi
    docker compose -p shiva-web "${files[@]}" "${env_files[@]}" "$@"
}

current_tag() { grep -E "^$(tag_var "$1")=" "$TAGS_FILE" 2>/dev/null | cut -d= -f2 || true; }

set_tag() {
    local var tmp
    var="$(tag_var "$1")"
    tmp="$(mktemp "$STATE/.tags.XXXXXX")"
    grep -vE "^$var=" "$TAGS_FILE" 2>/dev/null > "$tmp" || true
    echo "$var=$2" >> "$tmp"
    mv -f "$tmp" "$TAGS_FILE"
}

# Forgets a site's deployed tag, so site-status does not report a version that never passed its checks.
clear_tag() {
    local tmp
    tmp="$(mktemp "$STATE/.tags.XXXXXX")"
    grep -vE "^$(tag_var "$1")=" "$TAGS_FILE" 2>/dev/null > "$tmp" || true
    mv -f "$tmp" "$TAGS_FILE"
}

remember_tag() {
    local history="$STATE/$1.history"
    { echo "$2"; grep -vxF "$2" "$history" 2>/dev/null || true; } > "$history.new"
    mv -f "$history.new" "$history"
}

previous_tag() { sed -n '2p' "$STATE/$1.history" 2>/dev/null; }

# Starts the site with the tag in tags.env and waits until Docker reports it healthy.
start_site() {
    compose up -d --no-deps "$1" caddy >/dev/null
    local id
    id="$(compose ps -q "$1")"
    for _ in $(seq 1 30); do
        [[ "$(docker inspect -f '{{.State.Health.Status}}' "$id")" == "healthy" ]] && return 0
        sleep 2
    done
    return 1
}

# Requests every path in smoke/<site>.txt from inside Caddy's container, as Caddy itself would.
smoke_test() {
    local site="$1" path failed=0
    while read -r path; do
        [[ -z "$path" || "$path" == \#* ]] && continue
        if compose exec -T caddy wget -q -O /dev/null --header "X-Forwarded-Proto: https" \
            "http://$site:8080$path"; then echo "   OK   $path"; else echo "   FAIL $path"; failed=1; fi
    done < "$HOSTING/smoke/$site.txt"
    return "$failed"
}

verify_release_marker() {
    local site="$1" expected="$2" actual
    actual="$(compose exec -T caddy wget -q -O - --header "X-Forwarded-Proto: https" \
        "http://$site:8080/release.txt" | tr -d '[:space:]')"
    [[ "$actual" == "$expected" ]] || { echo "   FAIL /release.txt ($actual != $expected)"; return 1; }
    echo "   OK   /release.txt ($expected)"
}
