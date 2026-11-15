# ADR-0004: C#/.NET with Avalonia UI

**Status:** Accepted  
**Date:** 2026-11-15

## Context

The developer's strongest language is C#. The UI must run on Linux without a full desktop environment.

## Decision

Core logic in .NET class libraries without third-party dependencies; Avalonia for the graphical technician app; a command-line tool on the same core. Release builds are self-contained single files, so the ISO needs no .NET runtime package.

## Consequences

The core is testable without a UI. The GUI can fall back to software rendering on unusual graphics hardware.
