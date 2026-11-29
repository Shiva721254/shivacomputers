# SC-ASSIST-SEC-001 Phase 5 candidate, 28 November 2026

PARTIAL, NOT ACCEPTED. Baseline 625382af1c65c1ceb32c5297ecabe20bcfa15c3e; tree 752c2e18d281173ed314bf4bbfe00431c16ebe03. No builds, tests, dependency, application or CI execution.

UndoAsync now records Inconclusive regardless of executor completion, preserves completion/rollback and original-job linkage, and retains separate undo consent. Pure UnverifiedUndo policy tests cover completed and failed execution. No post-undo verification was invented. Catalogue, restore-point guards and restart consent remain unchanged.

## Blocked integration

- App/App.xaml.cs OnStartup elevates the whole UI. ASE-AC02 cannot hold without changing this out-of-scope file.
- MainViewModel RepairCoreAsync/FixAllAsync and Cleanup, Startup, Software and SoftwareUninstaller view models construct jobs and call execution paths directly. ApprovedAt is a caller assertion. No independent issuer binds an immutable reviewed batch to initiator, operation and parameters. Same-user IPC, caller-generated nonce and UAC alone do not prove intent. Broker implementation is stopped pending authorized trusted confirmation design and UI scope. Existing elevated routes remain unchanged; they have NOT been disabled or secured by this candidate.
- RepairAudit.Append silently drops persistence errors; direct callers need a coordinated audit result contract. Pre-effect durability and post-effect audit reporting remain unresolved.
- MainViewModel.UndoAsync still displays 'Undone: everything is back the way it was' from Completed. The runner/history verdict is corrected, but the out-of-scope UI claim remains. ASE-AC16 is PARTIAL.
- tests/ShivaAssist.Tests/ShivaAssist.Tests.csproj references Core only. Windows transport/executor test integration needs authorized project/reference changes. ToolRunner child cancellation and caller semantics also need review outside scope.

## Required design, not implemented

Keep UI unprivileged. Establish trusted confirmation of an immutable batch while preserving explicit batch approval UX and separate restart/undo consent. A trusted issuer must bind short-lived unpredictable one-shot authorization to the complete job and authenticated launch/process identity. Atomically consume in the helper; no reusable capability across restarts. Independently validate catalogue and parameter grammar before effects and require durable pre-effect audit. Both IPC peers need authentication, bounded frames, deadlines, disconnect handling and correlated job/operation/capability results. Never read caller-chosen result files. Positive privileged execution remains blocked until the trust root and integration scope are decided. No fake capability or permissive fallback was added.

Threats: compromised same-user caller, replay, substituted helper/result, arbitrary file transport, stale approval, cancelled wait with live child, missing audit and unverified success. Assets: privileged effects, consent, rollback state and accurate outcomes. Least privilege and deny-by-default are gates, not claimed properties of the unchanged baseline.

No new UI strings, dependencies or third-party assets. EN/NL resources remain unchanged. SBOM/licence audit, reviewer, signing, publication approval, version and support policy remain release gates. No version change. Other standard documentation paths are outside scope.

Independent ChatGPT source review is required. After separate runtime approval, platform-neutral history tests and isolated Windows negative suites on x64 and real ARM64 are required. The evidence archive maps all 20 criteria, records remaining negative-test coverage gaps and contains exact diffs, paths, checksums and method accounting.
