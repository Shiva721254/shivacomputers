# Changelog

All notable changes are recorded here. Versions follow [Semantic Versioning](https://semver.org/).

## [0.1.0] - 2026-11-15 (Release 0: prototype)

### Added
- Domain model: repair job with the six workflow stages, findings, consent, planned actions, approvals.
- Approval policy per safety class (R, C, W, D), including second confirmation and disk matching for destructive actions.
- Read-only diagnostic checks: hardware inventory, firmware/Secure Boot/TPM, battery wear, disk inventory with
  BitLocker detection and write-protection status, SMART/NVMe health, OEM key presence (masked).
- Diagnostic orchestrator: sequential, per-check time limits, failures become findings.
- Redaction of product keys and BitLocker recovery keys; keyed hashing of serial numbers.
- `shiva-rescue` command-line tool (`scan`, `devices`, `version`) with JSON export (`shiva.rescue.scan/1.0`).
- Kernel-level read-only guard (udev rule + script) for customer disks.
- Debian 13 live-build configuration, ISO build script, QEMU/OVMF safety test, GitHub Actions CI.
- Architecture decision records and licence register.
