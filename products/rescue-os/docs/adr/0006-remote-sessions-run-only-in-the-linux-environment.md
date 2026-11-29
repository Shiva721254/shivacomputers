# ADR-0006: Remote sessions run only in the Linux environment

**Status:** Accepted  
**Date:** 2026-11-15

## Context

Windows PE does not support Remote Desktop and is licensed only for deployment and recovery.

## Decision

Remote support (Release 3) runs in the Linux rescue environment and connects outbound to Shiva Remote Support.

## Consequences

Windows-only repair steps cannot be done remotely; they are scheduled on the bench or guided by phone.
