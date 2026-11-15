# ADR-0001: Build on existing distributions

**Status:** Accepted  
**Date:** 2026-11-15

## Context

Shiva Rescue OS needs mature driver support, security updates and proven recovery tools. Writing a kernel or operating system would consume the whole project.

## Decision

Build on Debian 13 (live-build) and Microsoft Windows PE. Engineering effort goes into the technician workflow and safety controls.

## Consequences

Driver and security updates come from Debian and Microsoft. We depend on their release cycles and licence terms.
