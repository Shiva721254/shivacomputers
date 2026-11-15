#!/usr/bin/env bash
# Builds the Shiva Rescue OS ISO.
#
# Requirements: a Debian 13 (trixie) host or container, root, live-build, and the .NET 10 SDK.
# CI runs this in a privileged debian:trixie container (.github/workflows/ci.yml).
#
# Usage: sudo scripts/build-iso.sh [--hash-key-file /path/to/hash.key]
set -euo pipefail

repo=$(cd "$(dirname "$0")/.." && pwd)
out="$repo/out"
hash_key_file="${SHIVA_HASH_KEY_FILE:-}"

while [ $# -gt 0 ]; do
    case "$1" in
        --hash-key-file) hash_key_file="$2"; shift 2 ;;
        *) echo "Unknown option: $1" >&2; exit 64 ;;
    esac
done

if [ "$(id -u)" -ne 0 ]; then
    echo "live-build needs root. Run with sudo." >&2
    exit 1
fi

for tool in lb dotnet; do
    command -v "$tool" >/dev/null || { echo "Missing tool: $tool" >&2; exit 1; }
done

version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$repo/Directory.Build.props")
commit=$(git -C "$repo" rev-parse --short HEAD 2>/dev/null || echo "unknown")
echo "==> Shiva Rescue OS $version ($commit)"

echo "==> Publishing technician tool (self-contained, linux-x64)"
dotnet publish "$repo/src/ShivaRescue.Cli/ShivaRescue.Cli.csproj" \
    --configuration Release --runtime linux-x64 --self-contained true \
    -p:PublishSingleFile=true -p:DebugType=none \
    --output "$repo/live/config/includes.chroot/usr/local/bin"

if [ -n "$hash_key_file" ]; then
    echo "==> Installing serial-hash key"
    install -m 0400 "$hash_key_file" "$repo/live/config/includes.chroot/etc/shiva-rescue/hash.key"
else
    echo "WARNING: no --hash-key-file given; the image will use the development key." >&2
fi

cat > "$repo/live/config/includes.chroot/etc/shiva-rescue/build-info" <<EOF
version=$version
commit=$commit
built=$(date -u +%Y-%m-%dT%H:%M:%SZ)
EOF

echo "==> Building image with live-build"
cd "$repo/live"
lb clean
lb config
lb build

mkdir -p "$out"
iso="$out/shiva-rescue-os-$version-amd64.iso"
mv -f shiva-rescue-os-amd64.hybrid.iso "$iso"
(cd "$out" && sha256sum "$(basename "$iso")" > SHA256SUMS)

# The key must never stay in the working tree.
rm -f "$repo/live/config/includes.chroot/etc/shiva-rescue/hash.key"

echo "==> Done: $iso"
cat "$out/SHA256SUMS"
