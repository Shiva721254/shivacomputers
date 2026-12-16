# SC-RECOVERY-SAFETY-001 Phase 5 source review

## Stage A update (14 December 2026): candidate for independent review

Built and tested (`dotnet test`: 149 unit + 11 integration passed; shellcheck clean). Not yet accepted:
independent review is required, and the VM test has not run yet because no ISO has been built.

| Phase 5 blocker | Stage A change | Evidence |
|---|---|---|
| Guard failure not consumed; diagnostics proceed | `LinuxDeviceAdmission` re-reads `/sys/class/block/<disk>[/<part>]/ro` before every device command; not `1` means refused (exit code of the guard is no longer relied on) | Unit tests: writable disk, writable partition, unreadable state |
| Executor has no device resolver | `ProcessCommandExecutor` now requires an `IDeviceAdmission` (constructor, no default); composition root picks enforce (rescue), observe (dev Linux) or refuse-all (other) | Unit tests; architecture tests still pass |
| Aliases, stale/reused nodes, hotplug | Only plain `/dev/<name>` paths admitted; identity (major:minor, size, serial/WWID) pinned on first use and re-checked before **and after** each command | Unit tests: identity change refused; result discarded when the device changes during a command |
| dm/LVM/md stacking | Any holder on the disk or a partition means refused (the udev rule excludes those devices from the guard) | Unit test: `holders/dm-0` |
| Manual VM harness | `test-vm.sh --auto` + guest `shiva-selftest`: diagnostic outcome, raw-write denial and hash in one unattended run; `--negative-control` proves detection | Pending: first CI run after the ISO builds |
| Rescue detection could fail open | Live medium **or** image build-info marks the rescue system | Unit test |

Still open, and not claimed: executable inode pinning (TOCTOU on tool paths); a root process inside the live
system can still run `blockdev --setrw` (the guard is a kernel flag, by design in ADR-07); technician/boot media
compatibility with the guard, which Stage B checks on real hardware.


28 November 2026. PARTIAL CANDIDATE, NOT ACCEPTED. Baseline e689f0769ea4be1e76ecb49226b31e00b455d2ad; tree 5871ea38b50ca56c7398efb2f648cb3c61bab2dd. No script, test, build, VM, device or dependency execution.

## Implemented source

The guard no longer probes labels or runs blockdev --setrw. It only sets the supplied device read-only and reads the state back, returning failure for absent nodes, failed operations or a state other than 1. This observation is transient, not proof of topology or hotplug safety. Labels never authorize writes. Missing boot identity grants no exemption; consequently a labelled rescue/technician disk is no longer automatically unlocked. Boot/technician-media compatibility is unverified and may be affected. Do not deploy this partial guard.

PermissionService rejects unknown safety values and requires nonblank, exactly matching command/action targets for non-read work. Existing metadata-only and consent policy remain. String equality does not establish canonical device identity. Existing approval expiry/consumption semantics have not been replaced. CommandValidator rejects unknown argument kinds and empty/control-character arguments while preserving manifest, target and timeout checks. Pure source tests exercise missing/empty/mismatched targets, unknown enum values and valid targets; they have not run.

The legacy VM harness now exits 78 (INCONCLUSIVE) when before/after hashes match; it cannot report PASS without evidence that the diagnostic and denied write actually ran. It remains a manual legacy harness, not the required automated scenario. No destructive command was executed.

## Consequential integration blockers

src/ShivaRescue.CLI/Composition.cs:72 constructs ProcessCommandExecutor without a device resolver. It is outside the 18-path list. Application and Infrastructure must not depend on the Linux adapter. A required injected identity contract therefore needs a coordinated composition-root change. Adding an optional resolver that silently permits existing execution would violate the assignment. No unused resolver skeleton or permissive default was introduced.

The existing udev rule excludes loop, RAM, optical, dm and md devices. No actual boot-provenance resolver or stable backing graph is wired into command admission. Removing all exclusions without that graph could disrupt the live system. The rule remains unchanged pending a coherent boot/topology design. The guard's exit failure is not consumed by ProcessCommandExecutor; diagnostics can still proceed after guard failure. Blocking them correctly requires the missing identity/read-only admission integration. No protection claim is made for dm-crypt, LVM, RAID, loop, multipath, aliases, reused device nodes or hotplug races. Boot identity and topology portions of this assignment are stopped on this scope conflict.

Executable ownership and open-object/TOCTOU checks remain unimplemented. A path hash alone does not pin the executed inode. A fresh path-based read-only observation would also not eliminate device replacement races. Determine a Linux execution-boundary strategy before claiming these gates.

The QEMU harness has no guest bootstrap/evidence agent and currently relies on an operator. A correct automated design needs a disposable guest-only fixture, bounded guest readiness/termination, actual diagnostic invocation/result, a controlled attempted write reaching the guest block layer with denial evidence, full hashes and cleanup evidence. Host disks must never be attached. Authorize the guest integration paths only after identifying the chosen mechanism; do not infer permission to build/boot an ISO. Synthetic labels and graphs must include spoofed rescue labels, sibling partitions, aliases, dm/LVM/md/loop chains and remapping, plus failed sysfs/blkid/blockdev calls. None of this runtime evidence exists for the candidate.

## Threat and release gates

Assets: customer data, boot source, technician destination, consent, honest diagnostic evidence. Threats: spoofed labels, unresolved backing chains, stale aliases, missing targets, argument injection, executable substitution and false test passes. Least privilege means no new write enablement. Existing releases/ISOs are not made safe by this source-only candidate.

No new dependency or third-party asset; no licence clearance is implied. Existing licence register, SBOM/dependency inventory, reviewer, version/support policy, signed acceptance and distribution approval remain mandatory. No ISO build or public distribution. Independent ChatGPT source review precedes separately authorized runtime verification. See the evidence archive for all 24 criterion verdicts and static accounting.
