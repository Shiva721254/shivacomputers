#!/usr/bin/env bash
# One-time setup of the website hosting on the STRATO VPS, next to SDM. Safe to run again: it never
# overwrites existing settings, data or certificates. Run as the admin user (shiva), not as root:
#   bash install.sh
# It uses sudo for: /srv/web, the backup timer and the firewall (ports 80 and 443).
set -euo pipefail

readonly WEB_ROOT=/srv/web
readonly SDM_CLONE="$HOME/shivacomputers"
HERE="$(cd "$(dirname "$0")" && pwd)"
readonly HERE
readonly WWW_DATA_UID=33

make_folders() {
    sudo mkdir -p "$WEB_ROOT"
    sudo chown "$USER:$USER" "$WEB_ROOT"
    mkdir -p "$WEB_ROOT"/{bin,state,config,backups,sources,caddy/enabled} \
        "$WEB_ROOT"/main-web/storage "$WEB_ROOT"/assist-site/{data,downloads}
    chmod 700 "$WEB_ROOT/config" "$WEB_ROOT/backups"
    sudo chown "$WWW_DATA_UID:$WWW_DATA_UID" "$WEB_ROOT/main-web/storage"
    sudo chmod 700 "$WEB_ROOT/main-web/storage"
}

# A second clone (not SDM's) so a website deploy never moves SDM's checkout. Same read-only deploy key.
clone_repository() {
    [[ -d "$WEB_ROOT/src/.git" ]] && return 0
    git clone --quiet "$(git -C "$SDM_CLONE" remote get-url origin)" "$WEB_ROOT/src"
}

copy_if_missing() { [[ -e "$2" ]] || install -m "$3" "$1" "$2"; }

copy_files() {
    install -m 755 "$HERE"/bin/* "$WEB_ROOT/bin/"
    copy_if_missing "$HERE/config/caddy.env.example" "$WEB_ROOT/config/caddy.env" 600
    copy_if_missing "$HERE/config/main-web.env.example" "$WEB_ROOT/config/main-web.env" 600
    copy_if_missing "$HERE/config/site.env.example" "$WEB_ROOT/config/assist-site.env" 600
    copy_if_missing "$HERE/config/site.env.example" "$WEB_ROOT/config/rescue-site.env" 600
    [[ -e "$WEB_ROOT/config/backup.pass" ]] || (umask 077; openssl rand -hex 32 > "$WEB_ROOT/config/backup.pass")
    [[ -e "$WEB_ROOT/assist-site/data/releases.json" ]] || install -m 644 \
        "$HERE/../assist-site/data/releases.json" "$WEB_ROOT/assist-site/data/releases.json"
}

install_msmtp_config() {
    local target="$WEB_ROOT/main-web/msmtprc"
    [[ -e "$target" ]] && return 0
    sudo install -m 640 -o root -g "$WWW_DATA_UID" "$HERE/config/msmtprc.example" "$target"
}

install_timer_and_firewall() {
    sudo install -m 644 "$HERE"/systemd/shiva-web-backup.* /etc/systemd/system/
    sudo systemctl daemon-reload
    sudo systemctl enable --now shiva-web-backup.timer
    sudo ufw allow 80/tcp && sudo ufw allow 443/tcp && sudo ufw allow 443/udp
}

make_folders
clone_repository
copy_files
install_msmtp_config
install_timer_and_firewall
echo "Done. Next: fill in $WEB_ROOT/config/caddy.env and $WEB_ROOT/main-web/msmtprc (see the move guide)."
