# ADR-0013: One shared host layer for every user interface; a built-in PDF writer

**Status:** Proposed (Stage C groundwork, December 2026; accepted after independent review)
**Date:** 2026-12-14

## Context

Release 1 adds an Avalonia technician app next to the CLI (ADR-0004). Until now the CLI's `Program.cs` held the job
lifecycle itself: recording consent, opening the job's audit log, running the workflow and storing the report. A
second user interface that copied that code could drift from it, and a drift here is a safety problem: a UI that
built its own executor, or forgot the consent record, would bypass the guards of ADR-0007 and ADR-0012.

Release 1 also needs the customer report as a PDF in Dutch and English (`GenerateRepairReport`). PDF libraries for
.NET either need native graphics libraries on the ISO (QuestPDF and others on SkiaSharp), carry commercial licence
conditions above a revenue limit (QuestPDF Community), or need a font resolver on Linux (PDFsharp 6).

## Decision

1. **`ShivaRescue.Hosting`** is the only composition root. `RescueHost` builds the executor, permission service,
   device admission and adapters; `DiagnosticSession` is the job lifecycle (consent → audit log → engine → JSON
   report → PDF). The CLI and the app both use it.
2. The app talks to the engine only through **`ITechnicianService`**, which exposes Application and Domain types
   only. An architecture test fails the build if `ShivaRescue.App` references Infrastructure or an adapter assembly.
3. The customer PDF is produced by a **small PDF 1.4 writer in `Application/Reporting/Pdf`**: A4, the standard
   Helvetica fonts with WinAnsi encoding (English and Dutch, including é, ë and €), no compression, no third-party
   code. It is built from the same `DiagnosticReport` as the JSON report and passes every engine text through the
   `Redactor`.

## Consequences

- One place to review for consent and guard behaviour; a fix there reaches both interfaces.
- No new licence or native dependency for reports; output is deterministic and testable byte for byte.
- Limits of the writer: no embedded fonts (not PDF/A), no images (no logo yet), characters outside Windows-1252
  print as `?`. If a logo or PDF/A archiving becomes a requirement, revisit this choice (embed a TrueType font, or
  adopt a library after a licence review).
- Finding summaries come from the rules in English. The PDF translates titles, statuses, verdicts and advice, and
  says that the details are technical measurements; translating every summary needs message keys in the rules
  (follow-up).
