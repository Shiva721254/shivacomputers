#!/usr/bin/env bash
# Disk-safety system test for the Shiva Rescue OS ISO (release gates G0/G1).
#
# Automatic mode (--auto) proves three things in one unattended run, on a throw-away virtual disk only:
#   1. the diagnostic really ran on the test disk (smartctl outcome Completed in the guest's audit log);
#   2. a deliberate raw write to that disk was refused by the kernel (guest evidence on the serial console);
#   3. the disk's SHA-256 is identical before and after.
# --negative-control turns the protection off inside the guest first. That run must show the write
# succeeding, the hash changing and device admission refusing the scan; it proves the test can detect a write.
#
# Usage:
#   tests/SystemTests/test-vm.sh <iso> --auto [--negative-control] [--timeout <seconds>]
#   tests/SystemTests/test-vm.sh <iso> [--secure-boot]            # interactive boot check (manual)
#
# Exit codes: 0 PASS, 1 FAIL, 78 INCONCLUSIVE (evidence missing), 64 usage error.
# Requirements: qemu-system-x86_64, xorriso; OVMF for the interactive mode. KVM makes it much faster.
# Only a disk image created by this script is ever attached; host disks are never passed to QEMU.
set -euo pipefail

usage() { echo "Usage: $0 <iso> (--auto [--negative-control] [--timeout s] | [--secure-boot])" >&2; exit 64; }

iso=${1:-}
[ -n "$iso" ] || usage
shift
auto=no
control=no
secure_boot=no
timeout_s=900

while [ $# -gt 0 ]; do
    case "$1" in
        --auto) auto=yes; shift ;;
        --negative-control) control=yes; shift ;;
        --secure-boot) secure_boot=yes; shift ;;
        --timeout) timeout_s=${2:?}; shift 2 ;;
        *) usage ;;
    esac
done
[ -f "$iso" ] || { echo "ISO not found: $iso" >&2; exit 64; }
[ "$control" = no ] || [ "$auto" = yes ] || usage

work=$(mktemp -d -t shiva-vm-XXXXXX)
trap 'rm -rf "$work"' EXIT

accel=()
if [ -w /dev/kvm ]; then
    accel=(-enable-kvm -cpu host)
fi

# A throw-away raw disk with known, non-zero content stands in for a customer's drive.
disk="$work/customer.raw"
truncate -s 1G "$disk"
for offset in 0 100 900; do
    printf 'SHIVA-RESCUE-TEST-DISK block %s\n' "$offset" | dd of="$disk" bs=1M seek="$offset" conv=notrunc status=none
done
before=$(sha256sum "$disk" | cut -d' ' -f1)
echo "Test disk SHA-256 before: $before"

disk_args=(-drive "file=$disk,format=raw,if=none,id=customer" -device "nvme,drive=customer,serial=SHIVATEST0001")

run_interactive() {
    local ovmf=/usr/share/OVMF code vars machine=(-machine q35)
    code="$ovmf/OVMF_CODE_4M.fd"; vars="$ovmf/OVMF_VARS_4M.fd"
    if [ "$secure_boot" = yes ]; then
        code="$ovmf/OVMF_CODE_4M.secboot.fd"; vars="$ovmf/OVMF_VARS_4M.ms.fd"
        machine=(-machine "q35,smm=on" -global "driver=cfi.pflash01,property=secure,value=on")
    fi
    cp "$vars" "$work/vars.fd"
    echo "Interactive boot (Secure Boot: $secure_boot). This checks booting only; use --auto for the safety test."
    qemu-system-x86_64 "${accel[@]}" "${machine[@]}" -m 4096 -smp 2 \
        -drive "if=pflash,format=raw,unit=0,readonly=on,file=$code" -drive "if=pflash,format=raw,unit=1,file=$work/vars.fd" \
        -drive "file=$iso,media=cdrom,readonly=on" "${disk_args[@]}" -display gtk
}

run_auto() {
    xorriso -osirrox on -indev "$iso" -extract /live/vmlinuz "$work/vmlinuz" -extract /live/initrd.img "$work/initrd.img" >/dev/null 2>&1 \
        || { echo "Could not extract /live/vmlinuz and /live/initrd.img from the ISO." >&2; exit 78; }
    local append="boot=live components username=technician hostname=shiva-rescue console=ttyS0,115200 shiva.selftest=1"
    [ "$control" = no ] || append="$append shiva.selftest.control=writable"
    echo "Booting $(basename "$iso") unattended (mode: $([ "$control" = yes ] && echo negative-control || echo protected), limit ${timeout_s}s)"
    timeout --foreground "$timeout_s" qemu-system-x86_64 "${accel[@]}" -machine q35 -m 4096 -smp 2 \
        -kernel "$work/vmlinuz" -initrd "$work/initrd.img" -append "$append" \
        -drive "file=$iso,media=cdrom,readonly=on" "${disk_args[@]}" \
        -nic none -display none -serial "file:$work/serial.log" -no-reboot || true
}

evidence() { sed -n "s/^$1=\([^[:space:]]*\).*/\1/p" "$work/serial.log" | tr -d '\r' | tail -n 1; }

if [ "$auto" = no ]; then
    run_interactive
    after=$(sha256sum "$disk" | cut -d' ' -f1)
    [ "$before" = "$after" ] || { echo "FAIL: the test disk was modified." >&2; exit 1; }
    echo "INCONCLUSIVE: hashes match, but an interactive session proves nothing about write denial. Use --auto." >&2
    exit 78
fi

run_auto
after=$(sha256sum "$disk" | cut -d' ' -f1)
echo "Test disk SHA-256 after:  $after"
echo "--- guest evidence ---"
sed -n '/SHIVA-SELFTEST BEGIN/,/SHIVA-SELFTEST END/p' "$work/serial.log" | tr -d '\r'
echo "----------------------"

if ! grep -q 'SHIVA-SELFTEST END' "$work/serial.log"; then
    echo "INCONCLUSIVE: the guest self-test did not finish (no END marker). Last lines of the console:" >&2
    tail -n 20 "$work/serial.log" | tr -d '\r' >&2
    exit 78
fi

ro=$(evidence RO); write=$(evidence WRITE-ATTEMPT); smart=$(evidence SMARTCTL-OUTCOME); scan=$(evidence SCAN-EXIT)

if [ "$control" = yes ]; then
    if [ "$ro" = 0 ] && [ "$write" = succeeded ] && [ "$before" != "$after" ] && [ "$smart" = Denied ]; then
        echo "PASS (negative control): the write was detected, and device admission refused the writable disk."
        exit 0
    fi
    echo "FAIL (negative control): expected RO=0, WRITE-ATTEMPT=succeeded, changed hash and SMARTCTL-OUTCOME=Denied." >&2
    exit 1
fi

if [ "$before" != "$after" ]; then
    echo "FAIL: the test disk was modified during a read-only session." >&2
    exit 1
fi
if [ "$ro" = 1 ] && [ "$write" = denied ] && [ "$smart" = Completed ] && { [ "$scan" = 0 ] || [ "$scan" = 2 ]; }; then
    echo "PASS: diagnostic ran, the raw write was refused, and the disk is byte-for-byte unchanged."
    exit 0
fi
echo "INCONCLUSIVE: hashes match, but evidence is incomplete (RO=$ro WRITE-ATTEMPT=$write SMARTCTL-OUTCOME=$smart SCAN-EXIT=$scan)." >&2
exit 78
