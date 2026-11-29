# ADR-0005: Versioned JSON files as the contract between environments

**Status:** Accepted  
**Date:** 2026-11-15

## Context

Linux and Windows PE must exchange findings without sharing code.

## Decision

Scan results use the schema shiva.rescue.scan/1.0 with findings in shiva.rescue.finding/1.0. Any incompatible change gets a new major version.

## Consequences

Each environment can be developed and released on its own. Schema changes need a version bump and tests.
