# ADR-0009: Clean Architecture as a modular monolith

**Status:** Accepted  
**Date:** 2026-11-15

## Context

The product combines diagnostics, repair, recovery, deployment and security functions that share rules, consent, logging and reporting. Separate tools per function would duplicate that knowledge.

## Decision

One solution with Clean Architecture layers: Domain (rules, no dependencies), Application (contracts, use cases, workflow engine, shared rules), Infrastructure (executor, configuration, audit) and platform adapters. Functional modules (Diagnostics, Repair, Recovery, Deployment, Security, Storage, Drivers, Licensing, Networking) start as folders inside Application and become separate projects only when a boundary proves useful. Dependencies point inward; ArchitectureTests enforce this in CI.

## Consequences

Business rules exist once. Adding Windows or WinPE means adding adapters, not changing rules. The modular monolith keeps one deployable unit per host.
