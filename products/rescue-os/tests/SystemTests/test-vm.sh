#!/usr/bin/env bash
# Legacy manual QEMU scenario. Hash equality alone is NOT a safety pass.
# Automated guest diagnostic execution and block-layer write-denial evidence remain blocked.
# Do not execute under the source-only Phase 5 authorization.
#
# Usage:
#   scripts/test-vm.sh out/shiva-rescue-os-0.1.0-amd64.iso [--secure-boot] [--headless]
#
# Requirements: qemu-system-x86_64 and OVMF (Debian/Ubuntu package "ovmf"). KVM makes it much faster.
set -euo pipefail

iso=${1:?"Usage: $0 <iso> [--secure-boot] [--headless]"}
shift
secure_boot=no
display=(-display gtk)

while [ $# -gt 0 ]; do
    case "$1" in
        --secure-boot) secure_boot=yes; shift ;;
        --headless) display=(-display none -serial mon:stdio); shift ;;
        *) echo "Unknown option: $1" >&2; exit 64 ;;
    esac
done

[ -f "$iso" ] || { echo "ISO not found: $iso" >&2; exit 1; }

ovmf_dir=/usr/share/OVMF
if [ "$secure_boot" = yes ]; then
    code="$ovmf_dir/OVMF_CODE_4M.secboot.fd"
    vars_template="$ovmf_dir/OVMF_VARS_4M.ms.fd"   # Microsoft keys enrolled, Secure Boot on
else
    code="$ovmf_dir/OVMF_CODE_4M.fd"
    vars_template="$ovmf_dir/OVMF_VARS_4M.fd"
fi
for f in "$code" "$vars_template"; do
    [ -f "$f" ] || { echo "Missing firmware file $f (install the 'ovmf' package)" >&2; exit 1; }
done

work=$(mktemp -d -t shiva-vm-XXXXXX)
trap 'rm -rf "$work"' EXIT
cp "$vars_template" "$work/vars.fd"

# A small raw disk with known content stands in for a customer's drive.
disk="$work/customer.raw"
truncate -s 2G "$disk"
printf 'SHIVA-RESCUE-TEST-DISK %s\n' "$(date -u +%s)" | dd of="$disk" bs=1M seek=100 conv=notrunc status=none
before=$(sha256sum "$disk" | cut -d' ' -f1)
echo "Customer test disk SHA-256 before: $before"

machine=(-machine q35)
if [ "$secure_boot" = yes ]; then
    # Secure Boot firmware needs SMM and a protected flash.
    machine=(-machine "q35,smm=on" -global "driver=cfi.pflash01,property=secure,value=on")
fi

accel=()
if [ -w /dev/kvm ]; then
    accel=(-enable-kvm -cpu host)
fi

echo "Booting $(basename "$iso") (Secure Boot: $secure_boot). Run 'sudo shiva-rescue scan', then power off the VM."
qemu-system-x86_64 \
    "${accel[@]}" \
    "${machine[@]}" \
    -m 4096 -smp 2 \
    -drive if=pflash,format=raw,unit=0,readonly=on,file="$code" \
    -drive if=pflash,format=raw,unit=1,file="$work/vars.fd" \
    -drive file="$iso",media=cdrom,readonly=on \
    -drive file="$disk",format=raw,if=none,id=customer \
    -device nvme,drive=customer,serial=SHIVATEST0001 \
    -netdev user,id=net0 -device virtio-net-pci,netdev=net0 \
    "${display[@]}"

after=$(sha256sum "$disk" | cut -d' ' -f1)
echo "Customer test disk SHA-256 after:  $after"
if [ "$before" = "$after" ]; then
    echo "INCONCLUSIVE: hashes match, but diagnostic execution and block-layer write denial are not proven." >&2
    exit 78
else
    echo "FAIL: the customer disk was modified during a read-only session." >&2
    exit 1
fi
