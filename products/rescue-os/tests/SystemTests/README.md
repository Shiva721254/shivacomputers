# System tests

`test-vm.sh` is the disk-safety test for release gates G0 and G1. It only attaches a throw-away disk image that it
creates itself (NVMe, serial `SHIVATEST0001`); host disks are never passed to QEMU.

```bash
# Unattended safety test: PASS = diagnostic ran, raw write refused, disk hash unchanged
tests/SystemTests/test-vm.sh out/shiva-rescue-os-<version>-amd64.iso --auto

# Negative control: protection switched off in the guest; PASS = the write is detected
tests/SystemTests/test-vm.sh out/shiva-rescue-os-<version>-amd64.iso --auto --negative-control

# Interactive boot check with UEFI firmware (optionally Secure Boot with Microsoft keys)
tests/SystemTests/test-vm.sh out/shiva-rescue-os-<version>-amd64.iso --secure-boot
```

Exit codes: 0 PASS, 1 FAIL, 78 INCONCLUSIVE (evidence missing), 64 usage error.

How `--auto` works: the script boots the ISO's kernel directly with `shiva.selftest=1` and the serial console on.
In the guest, `shiva-selftest.service` (inert without that flag) finds the test disk by its serial, records its
read-only state, runs `shiva-rescue scan`, reads the smartctl outcome from the audit log, then tries a raw
`dd` write. It prints `KEY=value` lines between `SHIVA-SELFTEST BEGIN` and `END`, and powers off. The host compares
the disk's SHA-256 before and after. Direct kernel boot tests the guard and the technician tool; booting through
GRUB and Secure Boot is checked separately with the interactive mode and on physical PCs.

CI runs both `--auto` modes when you start *Actions → rescue-os · CI → Run workflow* with "Build the live ISO" ticked.
Physical-device results are recorded per model in `docs/test-results/`.
