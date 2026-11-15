# ADR-0008: Windows PE agent: PowerShell or native

**Status:** Open  
**Date:** 2026-11-15

## Context

The Windows PE agent must run repair commands and write findings in the shared JSON format.

## Decision

To be decided in Release 2 after testing the WinPE-PowerShell and WinPE-NetFx optional components on the hardware matrix.

## Consequences

Until then no Windows PE code is written.
