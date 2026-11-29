# ADR-0007: Read-only by default, enforced at block-device level

**Status:** Accepted  
**Date:** 2026-11-15

## Context

UI discipline alone cannot prevent writes: any tool, mount or typing mistake could change a customer disk.

## Decision

A udev rule calls shiva-readonly-guard for every disk and partition, which sets it read-only in the kernel (blockdev --setro). udisks2 is masked so nothing is mounted automatically. Only drives labelled SHIVA_RESCUE, SHIVA_DATA, SHIVA_VAULT or Ventoy/VTOYEFI stay writable. The scan reports any writable customer disk as Degraded.

## Consequences

Writes need an explicit, approved unlock (Release 2). Verified on loop devices; partition handling is verified in the VM test.
