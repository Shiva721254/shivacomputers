# ADR-0011: Explicit capability results; configuration from the image only

**Status:** Accepted  
**Date:** 2026-11-15

## Context

Recovery environments often lack a tool, driver or permission. Silent fallbacks to other methods can be unsafe. Configuration on the writable shared partition could be altered.

## Decision

Adapters return Supported, Unsupported, Unavailable or Denied explicitly; actions map these to the same outcomes. No adapter falls back to an alternative method on its own. The tool manifest and workflows are read from the image (/usr/local/share/shiva-rescue/Configuration); the shared partition holds a reference copy only, until manifest signatures are verified (planned with the update service).

## Consequences

Reports show exactly what could not be checked and why. Updating workflows currently needs a new image.
