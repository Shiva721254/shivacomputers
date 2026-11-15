# Shiva Rescue OS

Bootable diagnostics, repair and recovery environment for Windows PCs, by Shiva Computers.
Product development plan: **SC-RO-PDP v2.0**.

> **Status: Release 0 (prototype), version 0.1.0.** All checks are read-only. Nothing in this version
> writes to a customer disk, and the live system blocks such writes at kernel level.

## What works now

| Area | Status |
|---|---|
| Domain model: job, six workflow stages, findings, consent, approvals | ✅ with tests |
| Approval policy per safety class (R, C, W, D) | ✅ with tests |
| Read-only checks: hardware, firmware/Secure Boot/TPM, battery, disks, BitLocker, SMART/NVMe, OEM key | ✅ with tests on recorded tool output |
| Secret redaction (product keys, BitLocker recovery keys) and serial hashing | ✅ with tests |
| `shiva-rescue` command-line tool with JSON export | ✅ runs on Linux |
| Kernel read-only guard (udev + `blockdev --setro`) | ✅ tested on loop devices; partitions to verify in VM |
| Debian 13 live-build configuration, ISO build, VM safety test, CI | ✍️ written, first ISO build pending |
| Avalonia technician GUI | ⏭ next (Release 1, phase 3) |
| Network check, PDF report, job database | ⏭ Release 1, phases 4–5 |

## Repository layout

```text
src/
  ShivaRescue.Domain/   Job, findings, consent, approvals, ApprovalPolicy (no dependencies)
  ShivaRescue.Core/     Orchestrator, redaction, serial hashing, recommendations, JSON export
  ShivaRescue.Linux/    sysfs/procfs reader, command runner (allow-list, no shell), checks
  ShivaRescue.Cli/      shiva-rescue command-line tool
tests/ShivaRescue.Tests/
  Fixtures/             Recorded smartctl and lsblk output
live/                   Debian live-build configuration (packages, hooks, read-only guard)
scripts/
  build-iso.sh          Build the ISO (Debian 13, root)
  test-vm.sh            Boot the ISO in QEMU/OVMF and prove the test disk is unchanged
docs/
  adr/                  Architecture decision records
  licence-register.md   Every shipped component and its licence
```

## Develop on your machine

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download). Works on Windows, macOS or Linux; the checks
themselves only produce real results on Linux.

```bash
dotnet build
dotnet test
```

Warnings are treated as errors. CI runs the same commands on every push (`.github/workflows/ci.yml`).

### Try the scan on a Linux machine or VM

```bash
dotnet run --project src/ShivaRescue.Cli -- scan
sudo dotnet run --project src/ShivaRescue.Cli -- scan --job SC-2026-0001 --out reports/scan.json
dotnet run --project src/ShivaRescue.Cli -- devices
```

Exit code `2` means at least one **critical** finding (for example, a failing drive).
Without root, drive health and the OEM key check are limited; the tool says so.

On a normal Linux PC the scan reports your own disks as **Degraded: writable**. That is correct: the read-only
guard only runs inside the live system.

### Example output

```text
STATUS     CHECK                    TARGET       SUMMARY
INFO       hardware.system          -            Dell Inc. Latitude 5420 · firmware 1.30.0
PASS       hardware.cpu             -            11th Gen Intel(R) Core(TM) i5-1145G7 @ 2.60GHz · 8 threads
INFO       hardware.memory          -            16 GB detected; run the extended test to verify
PASS       firmware.secureboot      -            Secure Boot enabled
DEGRADED   hardware.battery         BAT0         42% of design capacity; replacement advised
INFO       storage.inventory        nvme0n1      SAMPLE NVMe SSD 512GB · 512 GB · NVME · GPT · 4 partitions
PASS       storage.write-protection nvme0n1      Read-only at kernel level
CRITICAL   storage.health           nvme0n1      NVMe critical warning: available spare below threshold; ...
DETECTED   license.oem              -            OEM key in firmware (ends in VWXY9); verify the Windows edition and activation

Recommended next steps
  1. (C) [nvme0n1] Image this disk to encrypted technician storage before any repair. ...
```

## Build the live ISO

The ISO is built on Debian 13 with root rights, because live-build creates a full system image.

**Option A: GitHub Actions (easiest).** Push the repository to GitHub, open *Actions → CI → Run workflow*,
tick **Build the live ISO**, and download the `shiva-rescue-os-iso` artifact. Tags starting with `v` build it automatically.

**Option B: locally** in a Debian 13 VM or container:

```bash
sudo apt install live-build
# install the .NET 10 SDK, then:
head -c 32 /dev/urandom > ~/shiva-hash.key          # once; keep it safe, never commit it
sudo scripts/build-iso.sh --hash-key-file ~/shiva-hash.key
```

The ISO and `SHA256SUMS` are written to `out/`.

### Serial-hash key

Disk and device serial numbers are stored only as keyed hashes. The key lives in `/etc/shiva-rescue/hash.key`
on the image and is **not** in Git. In CI, store it as the repository secret `SHIVA_HASH_KEY`.
Without a key the tool uses a development key and prints a warning.

## Test the ISO (release gate G0)

```bash
sudo apt install qemu-system-x86 ovmf
scripts/test-vm.sh out/shiva-rescue-os-0.1.0-amd64.iso                 # UEFI
scripts/test-vm.sh out/shiva-rescue-os-0.1.0-amd64.iso --secure-boot   # UEFI + Secure Boot (Microsoft keys)
```

Inside the VM run `sudo shiva-rescue scan`, then power off. The script compares the SHA-256 of the virtual
customer disk before and after, and fails if a single byte changed.

Then write the ISO to a USB stick and boot at least three physical PCs. Record the results per model in
`docs/test-results/` (G0 exit criteria, development plan section 11).

## Safety rules for contributors

1. Checks in `ShivaRescue.Linux.Checks` are **read-only**. Anything that writes needs a `PlannedAction`
   and must pass `ApprovalPolicy.Evaluate` first (Release 2).
2. External tools run only through `ICommandRunner`: allow-listed, argument arrays, no shell, with a timeout.
3. Never log, print or export a product key, password or BitLocker recovery key. Use `Redactor`.
4. Every new parser gets a recorded fixture in `tests/ShivaRescue.Tests/Fixtures`.
5. Every new shipped component goes into `docs/licence-register.md` first.

## Next steps (Release 1)

1. Run the first ISO build and the VM safety test; boot three physical PCs (gate G0).
2. Avalonia technician app on top of `ShivaRescue.Core`: job intake, scan view, findings.
3. Network diagnostics check (FR-09).
4. SQLite job database and PDF report in Dutch and English (FR-06, FR-07).
