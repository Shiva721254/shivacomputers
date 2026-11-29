#!/usr/bin/env bash
# Assembles the shared resource partition of the Shiva rescue drive (architecture specification, section 10).
#
# It only copies files into a folder you name; it never partitions or formats anything.
# Prepare the drive first with Ventoy (Release 0) or the production partition layout (Release 1+),
# mount its data partition, then run:
#
#   build/BootableMedia/assemble-media.sh /media/$USER/SHIVA_DATA out/shiva-rescue-os-0.2.0-amd64.iso [winpe.iso]
#
# Resulting layout on the data partition:
#   Boot/            Linux rescue ISO (and Windows PE ISO, when built)
#   Core/            Release notes and build information
#   Tools/           Verified third-party tools (see tools/sources.json)
#   Installers/      Windows and Linux installation sources (added by the technician)
#   Drivers/         Driver packages by OS and architecture
#   Configuration/   Reference copy of workflows and tool manifest (the image's own copy is authoritative)
#   Reports/         Not used: reports belong on the encrypted SHIVA_VAULT drive
#   MANIFEST.sha256  Hash of every file, checked with: sha256sum -c MANIFEST.sha256
set -euo pipefail

target=${1:?"Usage: $0 <mounted data partition> <linux iso> [winpe iso]"}
linux_iso=${2:?"Usage: $0 <mounted data partition> <linux iso> [winpe iso]"}
winpe_iso=${3:-}
repo=$(cd "$(dirname "$0")/../.." && pwd)

[ -d "$target" ] || { echo "Not a directory: $target" >&2; exit 1; }
[ -f "$linux_iso" ] || { echo "ISO not found: $linux_iso" >&2; exit 1; }
if ! mountpoint -q "$target" 2>/dev/null; then
    echo "WARNING: $target is not a mount point. Continuing, but check that this is the rescue drive." >&2
fi

echo "==> Creating layout in $target"
for dir in Boot Core Tools Installers Drivers Configuration Reports; do
    mkdir -p "$target/$dir"
done

cat > "$target/Reports/README.txt" <<'EOF'
Customer reports are NOT stored here. They belong on the encrypted SHIVA_VAULT drive
(/srv/shiva-vault/Reports in the live system). This folder exists only to make that clear.
EOF

echo "==> Copying boot images"
cp -f "$linux_iso" "$target/Boot/"
if [ -n "$winpe_iso" ]; then
    cp -f "$winpe_iso" "$target/Boot/"
fi

echo "==> Copying reference configuration"
rm -rf "$target/Configuration/workflows"
mkdir -p "$target/Configuration/workflows"
cp -f "$repo/configuration/"*.json "$target/Configuration/"
cp -f "$repo/workflows/"*.json "$target/Configuration/workflows/"

cp -f "$repo/CHANGELOG.md" "$target/Core/"
git -C "$repo" rev-parse HEAD > "$target/Core/source-commit.txt" 2>/dev/null || echo "unknown" > "$target/Core/source-commit.txt"

echo "==> Writing MANIFEST.sha256"
manifest=$(mktemp)
(
    cd "$target"
    find . -type f ! -name MANIFEST.sha256 -print0 | sort -z | xargs -0 sha256sum
) > "$manifest"
mv "$manifest" "$target/MANIFEST.sha256"

echo "==> Done. Verify on any machine with: (cd $target && sha256sum -c MANIFEST.sha256)"
