# Changelog

All notable changes are recorded here. Versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased] - Stage C: network check and job database (December 2026)

### Added
- **Network check** (`CheckNetworkConnectivity`, FR-09): physical wired and wireless adapters from sysfs (driver,
  link; "unknown" with carrier counts as up), IPv4 address (DHCP vs self-assigned 169.254), default route, DNS
  servers. Only with a real address: one DNS lookup and one TCP connect to `shivacomputers.nl:443`, 4 s each.
  Shared rules in `NetworkRules`; not being connected is information, not a fault. Address/DNS/internet results are
  technician-only in the customer PDF. New workflow `network-check`; `full-diagnostics` 1.1 includes the check.
- **Job database** (`SqliteJobStore`, `shiva-jobs.db` in the reports root, ADR-0014): jobs, append-only consents,
  runs (with worst and headline status, report path) and documents; schema version 1; file mode 0600. The shared
  session saves every job, run and PDF. A job number reused for another customer is refused before anything is written.
- CLI `jobs` and `jobs show <job>`; app intake screen lists recent jobs, choosing one fills in job and customer.
- The CLI single file now carries the native SQLite library (`IncludeNativeLibrariesForSelfExtract`).

## Stage C groundwork: technician app and customer report (December 2026, merged)

### Added
- **`ShivaRescue.Hosting`**: the one composition root (`RescueHost`, moved from the CLI) and the job lifecycle
  (`DiagnosticSession`: consent → audit log → guarded engine → JSON report → PDF), shared by the CLI and the app.
  `ITechnicianService` is the app's only door to the engine (ADR-0013).
- **Customer PDF report** in Dutch and English (`Application/Reporting/Pdf`): built-in PDF 1.4 writer (Helvetica,
  WinAnsi, no dependencies, deterministic), verdict, results per component with coloured status, customer advice,
  page numbers. Technician-only items (test environment, guard status, routing) are left out; all engine text is
  redacted. The "nothing was changed" sentence appears only when every step that ran was a read action.
- CLI `scan --pdf nl|en`.
- **Avalonia technician app skeleton** (`ShivaRescue.App`, Avalonia 12.2.1): intake with consent, progress, results,
  save customer PDF, NL/EN switch, host banner; `--drm` for full-screen use without a desktop.
- Tests: PDF structure and content, NL/EN parity, shared session end to end, app view model, the app's dependency
  rule, and headless rendering of every screen (`tests/AppTests`, xUnit v3).

## Stage A: safety close-out (December 2026, merged)

### Added
- **Device admission** (`IDeviceAdmission`, `LinuxDeviceAdmission`): before and after every command scoped to a
  device, the executor checks sysfs. In the rescue system a disk is refused unless the disk and all its partitions
  report `ro = 1` and nothing is stacked on top (dm/LVM/md). A guard failure now blocks diagnostics on that disk.
- **Device identity pinning**: the executor remembers each device's identity (major:minor, size, serial/WWID) when
  first seen in a run. A later mismatch is refused, and a result from a device that changed mid-command is discarded.
- Hosts without a device adapter get `NoDeviceAdmission` (refuses every device); a development Linux host
  admits writable disks but says so in the audit record. There is no permissive default.
- **Automated VM disk-safety test**: `test-vm.sh --auto` boots the ISO unattended with a throw-away disk; the guest
  self-test (`shiva-selftest`, only with `shiva.selftest=1`) runs a scan and a deliberate raw write, and prints
  evidence on the serial console. PASS needs: diagnostic completed, write refused, hash unchanged.
  `--negative-control` proves the test detects a write.
- CI (`rescue-os-ci.yml`): manual "Build the live ISO" input restored, plus a VM disk-safety job that runs both modes.

### Fixed
- Every sysfs read failed on real hardware: sysfs reports 4096 bytes per attribute but returns fewer, so
  `File.ReadAllBytes` threw and `SystemRoot` treated the attribute as missing. Device admission therefore refused
  even a correctly read-only disk (first VM safety run, CI run #8), and the hardware, firmware and battery
  adapters silently lost data. `SystemRoot` now reads to end of file without trusting the length.
- The VM self-test also prints the refusal reason (`SMARTCTL-DETAIL`), so a failed run explains itself.

### Changed
- The rescue system is detected by the live medium **or** `/etc/shiva-rescue/build-info`, so enforcement fails safe.

## [0.2.1] - 2026-11-15 (Windows development)

### Fixed
- `SystemRoot` path check used `/` and rejected every path on Windows; it now uses the platform separator.
- A unit test created a folder with `:` in its name, which Windows does not allow.

### Added
- `.gitattributes`: Linux scripts and live-build files keep LF line endings when edited on Windows.
- README: developing on Windows (what works where, WSL 2, editors).

## [0.2.0] - 2026-11-15 (Unified architecture)

Restructured to the Unified Architecture Specification (SC-RO-UAS v2.1).

### Changed
- Solution renamed to `ShivaRescueOS.slnx`; projects follow Clean Architecture:
  `Domain`, `Application` (was Core), `Infrastructure` (new), `Adapters.Linux` (was Linux), `CLI` (was Cli).
- Diagnostic checks split into **platform adapters** (Linux: sysfs, lsblk, smartctl) that return normalized data,
  and **shared rules** in `Application/Rules` that judge it once for every platform (DRY).
- `scan` now runs the `full-diagnostics` **workflow**; reports use schema `shiva.rescue.scan/1.1`
  (adds the `workflow` block; all 1.0 fields unchanged).
- A healthy drive is reported as "No health problems reported" (SMART is evidence, not a lifetime guarantee).
- Every workflow run needs a job number and recorded consent (`--job`, `--consent`).
- Reports and a JSON-lines audit log are written per job to `--reports` (default: vault or `./reports`).
- Build files moved: `live/` → `build/Linux/`, `scripts/test-vm.sh` → `tests/SystemTests/`.

### Added
- `ICommandExecutor` with a **tool manifest** (`configuration/tool-manifest.json`): typed arguments, anchored device
  patterns, target scope, manifest safety class overrides the caller's, SHA-256 check for shared-partition tools,
  time limits, and an audit record for every request including refusals.
- `PermissionService`: one authorization policy for commands (consent for reads; approved planned action with
  matching target for copy/write/destructive).
- **Workflow engine**: JSON workflows (`workflows/`), action catalog and registry, strict loader, validator
  (approval gate before changing steps, CopyData consent, no continue-after-failure for changing steps),
  prerequisites, per-step time limits, stop/continue/route failure behaviour.
- Capability results (Supported / Unsupported / Unavailable / Denied) and the standard `OperationResult`
  (operation id, outcome, exit code, findings, remediation).
- Environment detection (Linux rescue, Linux, Windows, WinPE) and adapter selection in the composition root;
  hosts without adapters report Unsupported explicitly.
- CLI: `workflow list | validate | run`, `environment`.
- Workflows: `full-diagnostics`, `storage-health` (ready); `windows-startup-repair`, `safe-imaging` (defined; their
  repair actions arrive in Release 2, so validation reports them as not available and nothing runs).
- `build/WindowsPE/Build-WinPE.ps1` (written, not yet run), `build/BootableMedia/assemble-media.sh`.
- Architecture tests enforcing the dependency rule; integration tests with real processes and the shipped
  configuration. ADRs 0009–0012; ADR-0008 revised.

## [0.1.0] - 2026-11-15 (Release 0: prototype)

### Added
- Domain model, approval policy per safety class, read-only checks, redaction and serial hashing,
  `shiva-rescue` CLI with JSON export, kernel read-only guard, Debian 13 live-build configuration,
  ISO build script, QEMU/OVMF safety test, CI, ADRs 0001–0008, licence register.

## Phase 5 safety candidate (28 November 2026)

Source-only partial hardening: remove label-authorized write re-enablement; verify the guard's direct read-only observation; reject absent/mismatched write targets and unknown typed arguments. Hash equality in the legacy VM harness is now INCONCLUSIVE, not PASS. Canonical identity, boot/backing topology, diagnostic admission after guard failure and automated guest evidence remain BLOCKED. Do not deploy or distribute an ISO from this candidate. See docs/DISK-SAFETY-VERIFICATION.md. No build or tests were executed; historical verification statements do not verify this candidate.
