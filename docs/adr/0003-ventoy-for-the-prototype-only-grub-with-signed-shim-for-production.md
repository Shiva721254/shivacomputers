# ADR-0003: Ventoy for the prototype only; GRUB with signed shim for production

**Status:** Accepted  
**Date:** 2026-11-15

## Context

Ventoy makes multiboot testing fast, but its Secure Boot support relies on a Machine Owner Key that is identical on every Ventoy installation and, once enrolled, lets other unsigned code boot.

## Decision

Use Ventoy in Release 0 on test machines only. From Release 1 the media boots through GRUB and Debian's Microsoft-signed shim (live-build --uefi-secure-boot enable), which needs no MOK enrollment on customer devices.

## Consequences

Customer firmware is not changed. Devices with only the 2011 Microsoft CA or only the 2023 CA must both be in the test matrix.
