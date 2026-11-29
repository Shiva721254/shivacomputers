# ADR-0010: Workflows are versioned JSON over a controlled action catalog

**Status:** Accepted  
**Date:** 2026-11-15

## Context

Repair sequences change more often than code, and must be reviewable. Letting configuration carry commands would let a file edit run anything.

## Decision

Workflows (schema shiva.rescue.workflow/1.0) reference action IDs from the ActionCatalog; they never contain commands or paths. The loader rejects unknown properties. The validator rejects unknown actions, unimplemented actions, changing steps without a preceding RequestRepairApproval gate, copy steps without CopyData consent and changing steps that would continue after a failure. A step fails when it does not succeed or reports a critical finding; failure behaviour is stop, continue or route:<workflow>.

## Consequences

A workflow can be written before its actions exist; it simply does not run. Safety rules are checked before execution, not discovered during it.
