# ADR-0014: SQLite job database; a bounded network probe to our own site

**Status:** Proposed (Stage C, December 2026; accepted after independent review)
**Date:** 2026-12-14

## Context

Release 1 needs a local repair-job database (development plan: "local repair-job database"; architecture
specification: "SQLite job database where supported") and a network check that tests wired and wireless
connectivity, DHCP and DNS (FR-09). The specification also requires that all diagnostics work without a network.

## Decision

1. **Job database:** one SQLite file, `shiva-jobs.db`, in the reports root (the encrypted vault on the rescue system,
   so it is encrypted at rest with the reports). Tables `jobs`, `consents` (append-only), `runs`, `documents`;
   schema versioned with `PRAGMA user_version`; a newer schema is refused, never changed. Every value is a SQL
   parameter. The file is mode 0600. Library: Microsoft.Data.Sqlite (MIT) with the bundled SQLite (public domain)
   through SQLitePCLRaw (Apache-2.0). The CLI's single file carries the native library inside it.
2. **A job number belongs to one customer reference.** Reusing it for another customer is refused before anything
   is written. A second diagnosis for the same customer joins the job, with its own consent record.
3. **The database records; the files prove.** The JSON report and the audit log stay the evidence; the database
   points to them.
4. **Network probe:** only when an adapter has a real (non-169.254) IPv4 address does the check send anything:
   one DNS lookup of `shivacomputers.nl` and one TCP connection to port 443, each limited to 4 seconds. Our own site
   is used so the test reveals nothing to a third party. Offline, the check finishes at once with "not tested".
5. Address, DNS and internet results depend on the shop's network and are technician-only; the customer PDF shows
   the adapters and their links.

## Consequences

- Jobs survive a restart of the live system (when the vault is on persistent storage) and can be listed and
  reopened from the CLI (`jobs`, `jobs show`) and the app ("Recent jobs").
- Retention (deleting old jobs after the agreed period, AVG/GDPR) is not automated yet; that is a follow-up.
- If shivacomputers.nl is down, "internet not reachable" is reported although the network works; the DNS result
  still shows the network side. IPv6-only networks are not tested yet.
