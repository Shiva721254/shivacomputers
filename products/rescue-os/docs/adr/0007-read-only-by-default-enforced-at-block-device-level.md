# ADR-0007: Read-only by default, enforced at block-device level

**Status:** Accepted  
**Date:** 2026-11-15

## Context

UI discipline alone cannot prevent writes: any tool, mount or typing mistake could change a customer disk.

## Decision

A udev rule calls shiva-readonly-guard for every disk and partition, which sets it read-only in the kernel (blockdev --setro). udisks2 is masked so nothing is mounted automatically. Only drives labelled SHIVA_RESCUE, SHIVA_DATA, SHIVA_VAULT or Ventoy/VTOYEFI stay writable. The scan reports any writable customer disk as Degraded.

## Consequences

Writes need an explicit, approved unlock (Release 2). Verified on loop devices; partition handling is verified in the VM test.

## Phase 5 safety candidate (28 November 2026)

Source-only partial hardening: remove label-authorized write re-enablement; verify the guard's direct read-only observation; reject absent/mismatched write targets and unknown typed arguments. Hash equality in the legacy VM harness is now INCONCLUSIVE, not PASS. Canonical identity, boot/backing topology, diagnostic admission after guard failure and automated guest evidence remain BLOCKED. Do not deploy or distribute an ISO from this candidate. See docs/DISK-SAFETY-VERIFICATION.md. No build or tests were executed; historical verification statements do not verify this candidate.
