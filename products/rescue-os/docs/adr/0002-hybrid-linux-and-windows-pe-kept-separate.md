# ADR-0002: Hybrid Linux and Windows PE, kept separate

**Status:** Accepted  
**Date:** 2026-11-15

## Context

Linux has the strongest open hardware and recovery tooling; Windows-specific repair (BCD, DISM, Setup) is supported only from Windows.

## Decision

Linux is the primary environment and runs the technician application. Windows PE is a small, separate environment for Windows repair and deployment. No binary or GUI is assumed to run in both.

## Consequences

Two images to build and test. Data passes between them through files (ADR-0005).
