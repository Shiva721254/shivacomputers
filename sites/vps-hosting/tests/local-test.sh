#!/usr/bin/env bash
# shellcheck disable=SC2016,SC2329  # single quotes are eval'd later; functions run through check()
# End-to-end test of the VPS hosting on a Docker machine, without touching the real VPS or DNS.
# It builds a fake /srv/web in a temp folder, deploys all three sites from the current commit, switches
# the live hostnames on with Caddy's local certificate authority, and checks HTTPS, redirects, the real
# visitor address, the automatic rollback after a broken deploy, and site-rollback.
#   bash sites/vps-hosting/tests/local-test.sh            (from the repository root; needs ports 80/443)
set -euo pipefail

REPO="$(git rev-parse --show-toplevel)"
TEST_ROOT="$(mktemp -d /tmp/shiva-web-test.XXXXXX)"
readonly REPO TEST_ROOT
readonly ORIGIN="$TEST_ROOT/origin.git"
export WEB_ROOT="$TEST_ROOT/srv"
export MSMTP_BUILD="${MSMTP_BUILD:-1}"
readonly BIN="$WEB_ROOT/bin"
FAILURES=0

# On a failure the last lines of the command's output are shown, so a CI log says why.
check() {
    local name="$1" out; shift
    if out="$("$@" 2>&1)"; then echo "PASS $name"; return; fi
    echo "FAIL $name"
    FAILURES=$((FAILURES + 1))
    printf '%s\n' "$out" | tail -n 25 | sed 's/^/    | /'
}

https_status() {
    curl --noproxy '*' -sk -o /dev/null -w '%{http_code}' --resolve "$1:443:127.0.0.1" "https://$1$2"
}

expect_status() { [[ "$(https_status "$1" "$2")" == "$3" ]]; }

setup() {
    git clone --quiet --bare "$REPO" "$ORIGIN"
    git -C "$ORIGIN" update-ref refs/heads/main "$(git -C "$REPO" rev-parse HEAD)"
    mkdir -p "$WEB_ROOT"/{bin,state,config,backups,caddy/enabled,main-web/storage,assist-site/{data,downloads}}
    chown 33:33 "$WEB_ROOT/main-web/storage" && chmod 700 "$WEB_ROOT/main-web/storage"
    git clone --quiet "$ORIGIN" "$WEB_ROOT/src"
    prepare_vendor
    cp "$REPO"/sites/vps-hosting/bin/* "$BIN/"
    cp "$REPO/sites/assist-site/data/releases.json" "$WEB_ROOT/assist-site/data/"
    printf "ACME_EMAIL=test@example.com\nCADDY_EXTRA_GLOBAL=local_certs\nPREVIEW_USER=preview\nPREVIEW_HASH='%s'\n" \
        "$(docker run --rm caddy:2.11-alpine caddy hash-password --plaintext test-pass)" > "$WEB_ROOT/config/caddy.env"
    printf 'defaults\naccount default\nhost 127.0.0.1\nfrom website@shivacomputers.nl\n' > "$WEB_ROOT/main-web/msmtprc"
    openssl rand -hex 32 > "$WEB_ROOT/config/backup.pass"
}

# Build containers here have no internet, so main-web's production packages are installed beforehand.
# site-deploy's checkout keeps untracked files, so vendor/ survives every fetch.
prepare_vendor() {
    composer install --quiet --no-dev --optimize-autoloader --working-dir="$WEB_ROOT/src/sites/main-web"
}

# Caddy's local certificate authority (local_certs) signs the test certificates; trust it like a browser would.
trust_local_ca() {
    docker cp shiva-web-caddy-1:/data/caddy/pki/authorities/local/root.crt "$TEST_ROOT/root.crt"
    export CURL_CA_BUNDLE="$TEST_ROOT/root.crt"
}

push_commit() {
    local work="$TEST_ROOT/work"
    rm -rf "$work"; git clone --quiet -b main "$ORIGIN" "$work"
    eval "$1"
    git -C "$work" -c user.name=test -c user.email=test@example.com commit -qam "$2"
    git -C "$work" push --quiet origin HEAD:main
}

test_deploy_and_live() {
    local site
    for site in main-web assist-site rescue-site; do check "deploy $site" "$BIN/site-deploy" "$site"; done
    trust_local_ca
    for site in main-web assist-site rescue-site; do check "go-live $site" "$BIN/site-go-live" "$site"; done
    check "main /en is 200" expect_status shivacomputers.nl /en 200
    check "main /nl/contact is 200" expect_status shivacomputers.nl /nl/contact 200
    check "main /release.txt matches commit" bash -c "curl --noproxy '*' -sk --resolve shivacomputers.nl:443:127.0.0.1 https://shivacomputers.nl/release.txt | tr -d '[:space:]' | grep -qx '$(git -C "$WEB_ROOT/src" rev-parse HEAD)'"
    check "www redirects" expect_status www.shivacomputers.nl /en 301
    check "assist /en is 200" expect_status assist.shivacomputers.nl /en 200
    check "assist API health" expect_status assist.shivacomputers.nl /api/v1/health 200
    check "rescue /nl is 200" expect_status rescue.shivacomputers.nl /nl 200
    check "HTTP goes to HTTPS" bash -c "curl --noproxy '*' -s -o /dev/null -w '%{http_code}' --resolve rescue.shivacomputers.nl:80:127.0.0.1 http://rescue.shivacomputers.nl/en | grep -q 308"
    check "no Server header" bash -c "! curl --noproxy '*' -skI --resolve rescue.shivacomputers.nl:443:127.0.0.1 https://rescue.shivacomputers.nl/en | grep -qi '^server:'"
    check "assist sends HSTS over HTTPS" bash -c "curl --noproxy '*' -skI --resolve assist.shivacomputers.nl:443:127.0.0.1 https://assist.shivacomputers.nl/en | grep -qi '^strict-transport-security'"
}

# A throwaway container with a tiny page that prints REMOTE_ADDR, on main-web's network.
test_real_visitor_address() {
    local net="shiva-web_edge-main" image
    image="shiva-web/main-web:$(grep MAIN_WEB_TAG "$WEB_ROOT/state/tags.env" | cut -d= -f2)"
    printf '<?php echo $_SERVER["REMOTE_ADDR"];\n' > "$TEST_ROOT/ip.php"; chmod 644 "$TEST_ROOT/ip.php"
    docker run -d --rm --name ip-probe --network "$net" --ip 172.31.10.9 -e TRUSTED_PROXY=172.31.10.2 \
        -v "$TEST_ROOT/ip.php:/var/www/html/public/ip.php:ro" "$image" >/dev/null
    sleep 3
    check "Caddy passes the visitor address" bash -c "docker exec shiva-web-caddy-1 wget -qO- --header 'X-Forwarded-For: 203.0.113.7' http://172.31.10.9:8080/ip.php | grep -qx 203.0.113.7"
    check "spoofed header from elsewhere is ignored" bash -c "docker run --rm --network $net --ip 172.31.10.10 caddy:2.11-alpine wget -qO- --header 'X-Forwarded-For: 203.0.113.7' http://172.31.10.9:8080/ip.php | grep -qx 172.31.10.10"
    docker rm -f ip-probe >/dev/null
}

test_rollbacks() {
    local good
    good="$(grep RESCUE_SITE_TAG "$WEB_ROOT/state/tags.env" | cut -d= -f2)"
    push_commit 'echo "<?php syntax error" > "$work/sites/rescue-site/public/index.php"' "break rescue-site"
    check "broken deploy is refused" bash -c "! '$BIN/site-deploy' rescue-site"
    check "old version runs again" grep -qx "RESCUE_SITE_TAG=$good" "$WEB_ROOT/state/tags.env"
    check "rescue still 200 after refused deploy" expect_status rescue.shivacomputers.nl /en 200
    push_commit 'git -C "$work" checkout HEAD~1 -- sites/rescue-site/public/index.php; echo "<!-- v2 -->" >> "$work/sites/rescue-site/README.md"' "repair rescue-site"
    check "second deploy works" "$BIN/site-deploy" rescue-site
    check "site-rollback returns to the first version" "$BIN/site-rollback" rescue-site
    check "rolled back tag is active" grep -qx "RESCUE_SITE_TAG=$good" "$WEB_ROOT/state/tags.env"
}

prepare_standalone_repo() {
    local bare="$TEST_ROOT/standalone-main.git" work="$TEST_ROOT/standalone-work"
    git init --quiet --bare "$bare"
    mkdir -p "$work"
    cp -a "$REPO/sites/main-web/." "$work/"
    rm -rf "$work/vendor" "$work/.git"
    git -C "$work" init --quiet -b main
    git -C "$work" add -A
    git -C "$work" -c user.name=test -c user.email=test@example.com commit --quiet -m "standalone main-web"
    git -C "$work" push --quiet "$bare" HEAD:main
    mkdir -p "$WEB_ROOT/sources"
    git clone --quiet "$bare" "$WEB_ROOT/sources/main-web"
    cp -a "$WEB_ROOT/src/sites/main-web/vendor" "$WEB_ROOT/sources/main-web/vendor"
    git -C "$work" rev-parse HEAD
}

test_standalone_source() {
    local prev sha bare="$TEST_ROOT/standalone-main.git"
    prev="$(grep MAIN_WEB_TAG "$WEB_ROOT/state/tags.env" | cut -d= -f2)"
    sha="$(prepare_standalone_repo)"
    check "invalid standalone SHA is refused" bash -c "! '$BIN/site-deploy' main-web --source-repo '$bare' --source-commit badsha"
    check "deploy main-web from standalone repo" "$BIN/site-deploy" main-web --source-repo "$bare" --source-commit "$sha"
    check "standalone tag recorded" grep -qx "MAIN_WEB_TAG=ext-${sha:0:7}" "$WEB_ROOT/state/tags.env"
    check "standalone /release.txt matches SHA" bash -c "curl --noproxy '*' -sk --resolve shivacomputers.nl:443:127.0.0.1 https://shivacomputers.nl/release.txt | tr -d '[:space:]' | grep -qx '$sha'"
    check "standalone /en is 200" expect_status shivacomputers.nl /en 200
    check "rollback from standalone to monorepo" "$BIN/site-rollback" main-web
    check "monorepo tag restored" grep -qx "MAIN_WEB_TAG=$prev" "$WEB_ROOT/state/tags.env"
}

test_backup_and_off() {
    check "backup is written" "$BIN/site-backup"
    check "backup decrypts" bash -c "openssl enc -d -aes-256-cbc -pbkdf2 -pass file:$WEB_ROOT/config/backup.pass -in $WEB_ROOT/backups/web-*.enc | tar -tzf - | grep -q assist-site/data/releases.json"
    check "go-live --off removes the hostname" "$BIN/site-go-live" rescue-site --off
    check "rescue hostname no longer served" bash -c "! curl --noproxy '*' -sk -o /dev/null --max-time 5 --resolve rescue.shivacomputers.nl:443:127.0.0.1 https://rescue.shivacomputers.nl/en"
}

# Isolated stub backend: confirms the optional edge survives a Caddy recreation and stays private.
setup_bookkeeping_preview() {
    docker network create boekhouding-edge >/dev/null || return 1
    touch "$TEST_ROOT/boekhouding-network-created"
    mkdir -p "$TEST_ROOT/boekhouding-probe"
    printf 'boekhouding-preview\n' > "$TEST_ROOT/boekhouding-probe/index.html"
    docker run -d --rm --name "boekhouding-ci-probe-$$" --network boekhouding-edge --network-alias boekhouding-app \
        -v "$TEST_ROOT/boekhouding-probe:/srv:ro" caddy:2.11-alpine caddy file-server --listen :8080 --root /srv >/dev/null || return 1
    touch "$WEB_ROOT/config/boekhouding-edge.enabled"
    cp "$REPO/sites/vps-hosting/caddy/live/boekhouding-preview.caddy" "$WEB_ROOT/caddy/enabled/" || return 1
    bash -c 'source "$WEB_ROOT/bin/lib.sh"; compose up -d --no-deps caddy' || return 1
    sleep 5
}

test_bookkeeping_preview() {
    check "optional bookkeeping edge activates" setup_bookkeeping_preview
    check "bookkeeping requires preview password" expect_status shivaboekhouding.nl / 401
    check "authenticated bookkeeping route works" bash -c "curl --noproxy '*' -skf -u preview:test-pass --resolve shivaboekhouding.nl:443:127.0.0.1 https://shivaboekhouding.nl/ | grep -qx boekhouding-preview"
    check "bookkeeping www redirects" expect_status www.shivaboekhouding.nl / 301
    check "bookkeeping edge has only proxy and stub" bash -c "test \"\$(docker network inspect -f '{{len .Containers}}' boekhouding-edge)\" = 2"
    check "existing website remains available" expect_status shivacomputers.nl /en 200
}

# Synthetic isolated stub; the real Janaki app remains in its standalone repository.
setup_janaki_stub() {
    docker network create --internal janaki-preview-edge >/dev/null || return 1
    touch "$TEST_ROOT/janaki-network-created"
    docker run -d --rm --name "janaki-ci-probe-$$" --network janaki-preview-edge \
        --network-alias janaki-public-preview \
        -v "$REPO/sites/vps-hosting/tests/janaki-probe.Caddyfile:/etc/caddy/Caddyfile:ro" \
        caddy:2.11-alpine >/dev/null
}

write_janaki_credentials() {
    local hash
    hash="$(docker run --rm caddy:2.11-alpine caddy hash-password --plaintext "$JANAKI_TEST_PASS")"
    umask 077
    printf "JANAKI_PREVIEW_USER=janaki-reviewer\nJANAKI_PREVIEW_HASH='%s'\n" "$hash" \
        > "$WEB_ROOT/config/janaki-preview.env"
}

setup_janaki_route() {
    cp "$REPO/sites/vps-hosting/caddy/live/janaki-preview.caddy" "$WEB_ROOT/caddy/enabled/" || return 1
    bash -c 'source "$WEB_ROOT/bin/lib.sh"; compose config --quiet && compose up -d --no-deps caddy' || return 1
    sleep 5
    bash -c 'source "$WEB_ROOT/bin/lib.sh"; compose exec -T caddy caddy validate --config /etc/caddy/Caddyfile'
}

janaki_curl() {
    curl --noproxy '*' --cacert "$TEST_ROOT/root.crt" -sS \
        --resolve janaki-dev.sannasoft.com:443:127.0.0.1 "$@" https://janaki-dev.sannasoft.com/
}

expect_janaki_status() {
    local expected="$1"
    shift
    [[ "$(janaki_curl -o /dev/null -w '%{http_code}' "$@")" == "$expected" ]]
}

janaki_auth_body() {
    janaki_curl --fail --user "janaki-reviewer:$JANAKI_TEST_PASS" | grep -qx janaki-preview
}

janaki_preview_headers() {
    local headers
    headers="$(janaki_curl --fail --user "janaki-reviewer:$JANAKI_TEST_PASS" -D - -o /dev/null)" || return 1
    grep -qi '^X-Robots-Tag: noindex, nofollow' <<< "$headers" &&
        grep -qi '^Cache-Control: no-store' <<< "$headers" &&
        grep -qi '^Referrer-Policy: no-referrer' <<< "$headers"
}

check_janaki_access() {
    check "Janaki denies anonymous access" expect_janaki_status 401
    check "Janaki rejects bookkeeping credentials" expect_janaki_status 401 --user preview:test-pass
    check "Janaki accepts dedicated reviewer; Authorization stripped" janaki_auth_body
    check "Janaki noindex, no-store and no-referrer" janaki_preview_headers
    check "Janaki edge only proxy and stub" bash -c "test \"\$(docker network inspect -f '{{len .Containers}}' janaki-preview-edge)\" = 2"
    check "Janaki edge is internal" bash -c "docker network inspect -f '{{.Internal}}' janaki-preview-edge | grep -qx true"
    check "Existing main site remains available" expect_status shivacomputers.nl /en 200
    check "Existing assist remains available" expect_status assist.shivacomputers.nl /en 200
    check "Existing rescue remains available" expect_status rescue.shivacomputers.nl /nl 200
    check "Existing bookkeeping remains protected" expect_status shivaboekhouding.nl / 401
}

rollback_janaki_route() {
    rm -f "$WEB_ROOT/caddy/enabled/janaki-preview.caddy"
    bash -c 'source "$WEB_ROOT/bin/lib.sh"; compose exec -T caddy caddy validate --config /etc/caddy/Caddyfile && compose exec -T caddy caddy reload --config /etc/caddy/Caddyfile' || return 1
    rm -f "$WEB_ROOT/config/janaki-preview-edge.enabled"
    bash -c 'source "$WEB_ROOT/bin/lib.sh"; compose up -d --no-deps caddy' || return 1
    sleep 5
}

check_janaki_rollback() {
    check "Janaki rollback removes route and opt-in marker" rollback_janaki_route
    check "Janaki edge after rollback contains stub only" bash -c "test \"\$(docker network inspect -f '{{len .Containers}}' janaki-preview-edge)\" = 1"
    check "Existing main remains available after rollback" expect_status shivacomputers.nl /en 200
    check "Existing assist remains available after rollback" expect_status assist.shivacomputers.nl /en 200
    check "Existing rescue remains available after rollback" expect_status rescue.shivacomputers.nl /nl 200
    check "Existing bookkeeping remains protected after rollback" expect_status shivaboekhouding.nl / 401
}

test_janaki_preview() {
    JANAKI_TEST_PASS="$(openssl rand -hex 24)"
    check "Janaki starts disabled" bash -c 'test ! -e "$WEB_ROOT/config/janaki-preview-edge.enabled" && test ! -e "$WEB_ROOT/caddy/enabled/janaki-preview.caddy"'
    check "Janaki stub on isolated edge" setup_janaki_stub
    touch "$WEB_ROOT/config/janaki-preview-edge.enabled"
    check "Janaki marker without dedicated credentials fails closed" bash -c 'source "$WEB_ROOT/bin/lib.sh"; ! compose config --quiet'
    check "Janaki dedicated reviewer configuration" write_janaki_credentials
    check "Managed Caddy recreates with opt-in Janaki" setup_janaki_route
    check_janaki_access
    check_janaki_rollback
}

cleanup_janaki() {
    if [[ -f "$TEST_ROOT/janaki-network-created" ]]; then
        docker rm -f "janaki-ci-probe-$$" >/dev/null 2>&1 || true
        docker network disconnect -f janaki-preview-edge shiva-web-caddy-1 >/dev/null 2>&1 || true
        docker network rm janaki-preview-edge >/dev/null 2>&1 || true
    fi
}

cleanup() {
    cleanup_janaki
    docker compose -p shiva-web down -v --remove-orphans >/dev/null 2>&1 || true
    docker rm -f ip-probe >/dev/null 2>&1 || true
    if [[ -f "$TEST_ROOT/boekhouding-network-created" ]]; then
        docker rm -f "boekhouding-ci-probe-$$" >/dev/null 2>&1 || true
        docker network disconnect -f boekhouding-edge shiva-web-caddy-1 >/dev/null 2>&1 || true
        docker network rm boekhouding-edge >/dev/null 2>&1 || true
    fi
}

trap cleanup EXIT
setup
test_deploy_and_live
test_real_visitor_address
test_standalone_source
test_rollbacks
test_backup_and_off
test_bookkeeping_preview
check "restore rescue route after go-dark test" "$BIN/site-go-live" rescue-site
test_janaki_preview
echo "Failures: $FAILURES"
exit "$((FAILURES > 0))"
