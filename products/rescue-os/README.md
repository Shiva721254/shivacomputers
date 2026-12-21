# Shiva Rescue OS

Unified diagnostics, repair and recovery framework for Windows PCs, by Shiva Computers.

| Document | Reference |
|---|---|
| Product development plan | SC-RO-PDP v2.0 |
| Unified architecture specification | SC-RO-UAS v2.1 ([`docs/`](docs/)) |

> **Status: version 0.2.0.** Read-only diagnostics run end to end on Linux through the workflow engine.
> Nothing in this version writes to a customer disk; workflows that would are reported as not available.

## Architecture in one picture

```text
  CLI · Avalonia technician app (Release 1, skeleton) · Windows PE host (Release 2, ADR-0008)
        │  both start jobs through Hosting: one composition root + job lifecycle (ADR-0013)
        ▼
  Application ── modules (Diagnostics, Repair, …) · workflow engine · shared rules · reporting
        │  depends on contracts only (IStorageDiagnostics, ICommandExecutor, …)
        ▼
  Domain ── job, consent, approvals, ApprovalPolicy, findings, OperationResult      (no dependencies)

  Infrastructure ── command executor + tool manifest · permission checks · audit log · configuration
  Adapters.Linux ── sysfs/procfs, lsblk, smartctl                 (Adapters.Windows / .WinPE: planned)
```

Dependencies point inward; `ArchitectureTests` fail the build if they don't.

**DRY in practice:** an adapter only *measures* (for example, it turns `smartctl` JSON into `DriveHealthMetrics`).
Whether 8 pending sectors is critical is decided once, in `Application/Rules/StorageRules.cs`. A future Windows
adapter maps its own data to the same metrics, and the same rule judges it.

## What works now

| Area | Status |
|---|---|
| Workflow engine, JSON workflows, action catalog, validator | ✅ |
| Shared command executor, tool manifest, permission service, audit log | ✅ |
| Linux adapters: hardware, firmware/Secure Boot/TPM, battery, storage, SMART/NVMe, OEM key | ✅ |
| Shared rules and remediation advice | ✅ |
| CLI: `scan`, `workflow list/validate/run`, `devices`, `environment`; `scan --pdf nl\|en` | ✅ |
| Shared host layer (`ShivaRescue.Hosting`): one composition root and job lifecycle for CLI and app | ✅ Stage C groundwork, pending review |
| Customer PDF report in Dutch and English (built-in PDF writer, ADR-0013) | ✅ Stage C groundwork, pending review |
| Avalonia technician app: intake with consent, progress, results, save customer PDF | ✍️ skeleton; headless-tested, not yet on the ISO |
| Kernel read-only guard for customer disks | ✅ tested on loop devices |
| Device admission: no command on a disk that is not verified read-only; identity pinned per run | ✅ unit-tested (Stage A, pending review) |
| Automated VM disk-safety test (`test-vm.sh --auto`) and CI job | ✍️ written; first run with the first ISO |
| Debian live-build, ISO build, VM safety test, media assembly, CI | ✍️ written; first ISO build pending |
| Windows PE build script | ✍️ written; not yet run |
| Network check: wired/wireless adapters, link, DHCP address, DNS, internet (FR-09, ADR-0014) | ✅ Stage C, pending review |
| Job database (SQLite, `shiva-jobs.db` in the reports root): jobs, consents, runs, documents; CLI `jobs`, app "Recent jobs" | ✅ Stage C, pending review |
| App on the live ISO (kiosk) | ⏭ Release 1 |
| Imaging, Windows repair, installation, erasure | ⏭ Release 2 |

## Repository layout

```text
src/
  ShivaRescue.Domain/            Job, consent, approvals, ApprovalPolicy, findings, OperationResult
  ShivaRescue.Application/       Abstractions (contracts), Rules, Security, Workflows, Modules, Reporting
  ShivaRescue.Infrastructure/    Commands (executor, manifest), Audit, Configuration, Hosting, Platform
  ShivaRescue.Adapters.Linux/    sysfs/procfs reader, lsblk and smartctl parsers, Linux adapters
  ShivaRescue.Hosting/           Shared composition root, DiagnosticSession, ITechnicianService (ADR-0013)
  ShivaRescue.CLI/               shiva-rescue command-line host
  ShivaRescue.App/               shiva-rescue-app, Avalonia technician app (views, view models, NL/EN texts)
workflows/                       Versioned JSON workflows
configuration/                   tool-manifest.json
tools/                           Third-party tool sources (sources.json); binaries never committed
drivers/                         Driver packages by OS and architecture
build/
  Linux/                         Debian live-build config, read-only guard, build-iso.sh
  WindowsPE/                     Build-WinPE.ps1
  BootableMedia/                 assemble-media.sh (shared partition layout + MANIFEST.sha256)
tests/
  UnitTests/                     Rules, adapters, executor, workflows, architecture rules
  IntegrationTests/              Real processes, shipped configuration, end-to-end workflow and job session
  AppTests/                      Technician app: view model, dependency rule, headless rendering (xUnit v3)
  SystemTests/                   test-vm.sh (QEMU/OVMF, proves the customer disk is unchanged)
docs/                            Specification, ADRs, licence register, test results
```

## Develop

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet build ShivaRescueOS.slnx
dotnet test ShivaRescueOS.slnx
```

Warnings are errors. CI runs build, tests and shellcheck on every push.

### Developing on Windows

Everything except the actual hardware checks works on Windows:

| Task | On Windows |
|---|---|
| Edit, build, unit and integration tests | ✅ `dotnet build` / `dotnet test` (Linux-only integration tests skip themselves) |
| `environment`, `workflow list`, `workflow validate` | ✅ |
| `scan`, `devices` with real results | Reports **Unsupported** on Windows by design; run them in WSL 2 (Ubuntu) or a Linux VM |
| Build the USB image (ISO) | Through GitHub Actions; no Linux needed on your PC |
| Test the ISO | Hyper-V or VirtualBox with UEFI enabled, or `tests/SystemTests/test-vm.sh` in WSL 2 |

Editors: Visual Studio 2026 opens `ShivaRescueOS.slnx` directly; with an older Visual Studio use
VS Code with the C# Dev Kit, or JetBrains Rider. `.gitattributes` keeps the Linux scripts in LF line endings,
so they still work after you edit them on Windows.

To run a real scan in WSL 2: install the .NET 10 SDK and `smartmontools` inside Ubuntu, then run
`sudo dotnet run --project src/ShivaRescue.CLI -- scan --job SC-2026-0001 --consent test` from the repository
folder (reachable under `/mnt/c/...`). WSL shows virtual disks, so drive health will be limited.

## Use the CLI (Linux)

```bash
dotnet run --project src/ShivaRescue.CLI -- environment
dotnet run --project src/ShivaRescue.CLI -- workflow list
sudo dotnet run --project src/ShivaRescue.CLI -- scan --job SC-2026-0142 --consent signed-intake-form --customer CUST-001
sudo dotnet run --project src/ShivaRescue.CLI -- workflow run storage-health --job SC-2026-0142 --consent signed-intake-form
dotnet run --project src/ShivaRescue.CLI -- workflow validate windows-startup-repair
sudo dotnet run --project src/ShivaRescue.CLI -- workflow run network-check --job SC-2026-0142 --consent signed-intake-form
dotnet run --project src/ShivaRescue.CLI -- jobs                     # recent jobs from the job database
dotnet run --project src/ShivaRescue.CLI -- jobs show SC-2026-0142   # consents, runs and documents of one job
```

| Exit code | Meaning |
|---|---|
| 0 | Completed, no critical findings |
| 2 | Critical finding, or routed to a safe path (for example `safe-imaging`) |
| 3 | Workflow invalid, blocked (consent/approval) or stopped |
| 1 | Usage or configuration error |

Each run writes `<reports>/<job>/<workflow>-<time>.json` (schema `shiva.rescue.scan/1.1`) and appends to
`<reports>/<job>/audit.jsonl`. With `--pdf nl` or `--pdf en` it also writes the customer report
`<workflow>-<time>-nl.pdf`, and the audit log records it. Every job, consent, run and PDF is also recorded in the
job database `<reports>/shiva-jobs.db` (ADR-0014). A job number belongs to one customer reference: reusing it for
another customer is refused. The network check sends traffic only when an adapter has an address: one DNS lookup
and one TCP connection to `shivacomputers.nl:443`, at most 4 seconds each. On a normal Linux PC your own disks show as **Degraded: writable**; that is correct,
because the read-only guard only runs inside the live system.

## Use the technician app

```bash
export AVALONIA_TELEMETRY_OPTOUT=1                        # optional: no anonymous Avalonia build telemetry
sudo dotnet run --project src/ShivaRescue.App              # window (desktop, WSL 2 with WSLg, or X11)
sudo dotnet run --project src/ShivaRescue.App -- --drm     # full screen without a desktop (how the live USB will run it)
```

The app has three screens: **intake** (job number, customer reference, how consent was given, and a consent
checkbox; nothing runs without them), **progress** (one line per workflow step) and **results** (findings, the
technician's next steps, and buttons that save the customer PDF in Dutch or English next to the JSON report).
A banner shows whether customer disks are protected: green on the rescue system, amber on a development PC.
It reaches the engine only through `ITechnicianService` in `ShivaRescue.Hosting`, the same job lifecycle as the CLI.

Headless screenshots of every screen: `SHIVA_SCREENSHOT_DIR=/tmp/shots dotnet test tests/AppTests/ShivaRescue.AppTests/ShivaRescue.AppTests.csproj`.

## Add a workflow

1. Create `workflows/<id>.json` with schema `shiva.rescue.workflow/1.0`, using action IDs from
   `Application/Workflows/ActionCatalog.cs`.
2. Run `shiva-rescue workflow validate <id>`. The validator enforces: Diagnose consent; an approval gate before any
   step that copies or changes data; CopyData consent for copy steps; no "continue" after a failed changing step.
3. The integration tests validate every shipped workflow in CI.

## Add a tool

1. Add an entry to `configuration/tool-manifest.json`: platforms, executable name, search paths, safety class,
   time limit, exact allowed arguments, anchored device pattern, and SHA-256 if it ships on the shared partition.
2. Record source and licence in `tools/sources.json` and `docs/licence-register.md`.
3. Call it only through `ICommandExecutor` with typed `CommandArgument`s.

## Build and test the ISO

```bash
sudo build/Linux/build-iso.sh --hash-key-file ~/shiva-hash.key      # Debian 13, root
tests/SystemTests/test-vm.sh out/shiva-rescue-os-0.2.1-amd64.iso --auto            # unattended safety test
tests/SystemTests/test-vm.sh out/shiva-rescue-os-0.2.1-amd64.iso --secure-boot     # interactive boot check
build/BootableMedia/assemble-media.sh /media/$USER/SHIVA_DATA out/shiva-rescue-os-0.2.1-amd64.iso
```

Or let CI build it: *Actions → rescue-os · CI → Run workflow → tick "Build the live ISO"*. This also runs the VM disk-safety test. Store the serial-hash key as the repository
secret `SHIVA_HASH_KEY`.

## Safety rules for contributors

1. Every external tool goes through `ICommandExecutor` and the tool manifest. No `Process.Start` anywhere else.
2. Anything that copies or changes data needs a `PlannedAction`, customer approval and `PermissionService` approval.
3. Adapters measure; rules judge. Never put a threshold in an adapter.
4. Return Unsupported or Unavailable explicitly. Never fall back silently to another method.
5. Never log, print or export a product key, password or BitLocker recovery key. Use `Redactor`.
6. Every parser gets a recorded fixture; every shipped component goes into the licence register first.

## Phase 5 safety candidate (28 November 2026)

Source-only partial hardening: remove label-authorized write re-enablement; verify the guard's direct read-only observation; reject absent/mismatched write targets and unknown typed arguments. Hash equality in the legacy VM harness is now INCONCLUSIVE, not PASS. Canonical identity, boot/backing topology, diagnostic admission after guard failure and automated guest evidence remain BLOCKED. Do not deploy or distribute an ISO from this candidate. See docs/DISK-SAFETY-VERIFICATION.md. No build or tests were executed; historical verification statements do not verify this candidate.
