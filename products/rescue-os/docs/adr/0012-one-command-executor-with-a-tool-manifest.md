# ADR-0012: One command executor with a tool manifest

**Status:** Accepted  
**Date:** 2026-11-15

## Context

Several modules run external tools. Duplicating execution, validation and logging per module invites inconsistent safety checks.

## Decision

All external tools run through ICommandExecutor. A request names a tool ID from the manifest (configuration/tool-manifest.json) and passes typed arguments: flags and literals must be listed for that tool; device arguments must match the tool's anchored pattern and equal the request target. The manifest's safety class overrides the caller's. The PermissionService authorizes (consent for reads, approved planned action with matching target for anything else). Tools on the shared partition carry a SHA-256 that is verified before each run. Every request, including refusals, is written to the audit log.

## Consequences

Adding a tool is a reviewed manifest change. Callers cannot pass free text to a process.
