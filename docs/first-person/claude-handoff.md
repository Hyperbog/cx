# Claude handoff | First-person Neverwinter Nights: Enhanced Edition

**Project** [Hyperbog/cx](https://github.com/Hyperbog/cx) · **Branch** `main` only · **Target** Windows x64, NWN:EE 8193.37-17, local single-player with the embedded host.

**Checkpoint** Phase 1 repository consolidation is complete. Phase 2 gameplay qualification has **not started**. The last reviewed source before this document is [7de56d64032bb6b0be23e2e7976c78ccc9193abb](https://github.com/Hyperbog/cx/commit/7de56d64032bb6b0be23e2e7976c78ccc9193abb). The gameplay implementation is **RC3 ARCH5**. This is a self-contained briefing for an engineer joining without the preceding conversation. File paths are relative to the repository root unless a directory is specified. If reading a downloaded copy, open the repository for the relative links.

**Jump to a section**

1. [Mission and first steps](#handoff-1)
2. [Source history](#handoff-2)
3. [Evidence ledger](#handoff-3)
4. [Build and settings](#handoff-4)
5. [Log analysis](#handoff-5)
6. [Host ownership](#handoff-6)
7. [Wall sliding](#handoff-7)
8. [Body and equipment](#handoff-8)
9. [Camera](#handoff-9)
10. [Hover names](#handoff-10)
11. [Gameplay comparison](#handoff-11)
12. [Build and CI](#handoff-12)
13. [Next decision](#handoff-13)

<a id="handoff-1"></a>

## 1. Start here

The owner wants a genuine first-person RPG experience in NWN:EE. They want to see their own animated body, look out from the character's eyes, move naturally along architecture, fight and jump fluidly, and interact only with things they can see. The game still owns movement and combat. The owner reports that general movement, jumping, combat and other gameplay were satisfactory on ARCH4. These are regression baselines. They are easy to damage while trying to fix walls.

**Your first task when asked to continue is to establish what ARCH5 actually does in a real session.** Several fixes and observations are already implemented. No verified ARCH5 gameplay session is available to the author of this handoff. Do not present the three ARCH4 defects as confirmed ARCH5 failures or claim they are fixed.

| Priority | Player experience | What an engineer must separate |
| --- | --- | --- |
| A · Slide | Holding forward plus strafe into a facade used to glide smoothly. ARCH4 felt jittery and considerably worse than an earlier build. | Input filtering, emitted commands, predicted travel, actual host travel, correction, animation and rendered camera motion. |
| B · Clipping | Clipping improved but remained. The owner confirmed an earlier screenshot showed the eye inside an exterior building wall. | Body penetration, animated gear penetration and a camera crossing can happen independently. Check for trapping, walking in place and inability to retreat as well. |
| C · Hover | NPC, chest and other object names can appear through opaque walls or buildings. | Which native pick ran, what geometry was tested, which object won and which UI path displayed or retained the name. |

A legal native root position can place an animated shoulder, sword or eye beyond an exterior face. A pickable object's expanded selection box can also be in front of a surface that hides the object. These are reasons to investigate separate mechanisms. **No single cause has been proved for all symptoms.**

### First 30 minutes

1. Confirm the repository, current main SHA and working tree. Check for changes since this handoff. Do not reset anyone's working tree. The upstream project [nwncxee/cx](https://github.com/nwncxee/cx) is the foundation. Use the Hyperbog fork for this work.
2. Read [current architecture](architecture.md), [issues](issues.md), [candidate record](testing.md), [build history](history.md), [ARCH5 validation](../release-arch5-validation.md) and [active-action observations](../efp-active-action-observation.md). Follow the implementation and the live evidence when old notes disagree. Read the root [CLAUDE.md](../../CLAUDE.md), build, coding and testing guidance for project conventions.
3. Identify the actual installed DLL, effective configuration and log session. Search available uploads for a newer complete log before asking the owner to reproduce anything. The same filename has been reused. See sections 3 and 4.
4. If an ARCH5 log exists, run both readers in section 5. Identify which paths were exercised and align them to the owner's symptoms. If the session is missing, do the source comparisons, fixture review and independent hover call tracing first. Request one targeted capture with the minimum missing evidence.
5. Report the evidence by defect. Recommend the smallest next experiment and a falsifying result for each hypothesis. Leave enforcement disabled. Avoid starting ARCH6 merely because the code compiles.

### Collaboration and project boundaries

- The owner prefers tested, reviewable commits directly to `Hyperbog/cx` on `main` when implementation is requested. Keep unrelated changes separate. Check the expected parent before updating the branch. Never force-push. Report the SHA, verification actually performed and remaining gaps. Use the permissions available in your own session.
- This document is a handoff. It does not itself request an installation, gameplay change, new release, message to another person or external publication. Keep the original game executable, DLLs, saves, private logs and personal paths out of Git. No upstream outreach.
- The original independent audit referred to HF1 as current and asked for investigation before patching. Subsequent approved work produced ARCH4, ARCH5 and repository cleanup. Preserve that investigation-first standard. Older audit instructions and build names are historical context.
- Preserve character-dependent movement speed (CBMS), including race, class and relevant physical stats. The owner does **not** want encumbrance, a new jogging mode or tabletop jump checks. Preserve movement rates, native timing, combat animation sync, jump timing and landing, equipment handling, camera framing, third person and legitimate recovery.
- Do not solve clipping by permanently hiding the body, inflating personal space globally, snapping the player backward, forcing facing, replacing a native path, inventing detours, disabling correction or making speculative native writes. A readable pointer is insufficient evidence of lifetime. Avoid changing global picking, floor selection, GUI, inventory, targeting or network behavior.
- A name seen through a wall is a visibility bug. A camera beyond a wall can make its own ray start on the wrong side. Test hover from a verified unobstructed eye position first, then repeat while pressed against the facade.

<a id="handoff-2"></a>

## 2. Build history and terminology

The original audit, the earlier numbered architecture patches and the current roadmap use overlapping numbers. In this document **Phase 1** means repository consolidation and **Phase 2** means ARCH5 gameplay qualification. The earlier “Phase 5” prediction observer is already part of ARCH5. Do not apply an old HF1 patch over current main.

| Commit on main | Role and relevance |
| --- | --- |
| `ae9e4eee9f42947bac18841b6bbd48cce65247e2` | RC3 HF1 startup hotfix and historical working fallback. [Packaging run](https://github.com/Hyperbog/cx/actions/runs/49456365764). The accessible raw log is from here. |
| `80218c0fe821de922e9c538a0bc9936d93513131` | Active-action observation, separated ownership failures and scoped host observations. |
| `c013bdbc9f1b5acbfc56299b999f3afcae25ec2a` | Offline camera envelope constraint and fixtures. |
| `4ecd978aa187590575d18e32b53a1ee854086afd` | Frozen-scene body and camera review fixtures. |
| `981d96c0786e808d2b2865acf9753ddd29616520` | Camera replay diagnostics without authority to publish a constrained live eye. |
| `62a619a146af340ea3e22d51b617b07216e6795c` | ARCH4 runtime. Grounded input continuity and scoped native probes. Full requested input reconsidered each update. |
| `18270b8b0ea44d980dc56e55dae56b2e4cb485a7` | ARCH4 packaging. [Run 49663126950](https://github.com/Hyperbog/cx/actions/runs/49663126950). Owner launched and exercised it. |
| `ee70dba3be3df493181086bf2f2c40a46ea8ccf0` | ARCH5 runtime. Restored axis preference, temporal observations, independent geometry inventory, simulated camera rejoin and scoped feedback occlusion. |
| `4d29841f19d3c484587643540ee84204aea1eb7d` | Original ARCH5 package. [Windows run 49702455520](https://github.com/Hyperbog/cx/actions/runs/49702455520). Use this identity when checking the original download. |
| `2cd3a2cf0c173d55282af66f2d1c4da3df76451d` | Phase 1 documentation, CI coverage and staging rules. |
| `7de56d64032bb6b0be23e2e7976c78ccc9193abb` | Phase 1 workflow and packaging consolidation. Tree `e944e778c2bc78ae3c5fc699e4a4736f18e43dd8`. No managed or native gameplay changes in either cleanup commit. |

The qualified ARCH5 runtime tree is `2fa6aae137383a9b0c57eb62a17294b8625a27ac`. A commit identifies source history, a tree identifies repository content, and a file digest identifies a specific binary. A new build of unchanged runtime source can have different embedded version metadata and hashes. Keep these identifiers separate.

Useful read-only comparisons from the repository root, with the relevant history available locally.

```sh
git remote -v
git status --short --branch
git rev-parse HEAD
git log -12 --oneline main
git diff ae9e4ee 62a619a -- managed/Services/Camera/CameraDriveService.cs managed/Services/Camera/GroundInputPolicy.cs managed/Services/Camera/StepGuardService.cs
git diff 62a619a ee70dba -- managed/Services/Camera managed/Services/WorldCollision managed/Alloy/Db managed/Alloy/Seam
git diff --stat ee70dba 7de56d6 -- managed native
git log --oneline -- managed/Services/Camera/GroundInputPolicy.cs
```

If the earlier smooth build is unidentified, HF1 is a useful code comparison. The owner did not tie the best subjective slide to a verified binary hash. Do not silently choose that historical winner.

<a id="handoff-3"></a>

## 3. Evidence ledger

### A. Accessible raw HF1 session

The available `cx.log` was 7,575,442 bytes. Its first build line identifies `ae9e4eee`. Its SHA-256 was `0f7145c1a84e2229ebeab18e690d16fcf019670eecad7e1a484d75c2a2f8f57a`. The qualification reader was rerun during handoff preparation. It reported 92 cumulative rows. The last sample had these values.

| Metric | Value |
| --- | ---: |
| HostUpdate / OwnerOrQueueMiss | 8,218 / 8,218 |
| StepScope / MatchedLine / ScheduledLine | 0 / 0 / 0 |
| ClientOverlapCandidate / ClientOverlapBlocked | 15 / 15 |
| NativeBlockedSlideBracket | 41 |
| AiConfirmed / PredictionInstallInvoked | 0 / 0 |

The host step review was unreachable in that capture. The legacy counter combines multiple rejection reasons. It cannot assign all 8,218 misses to one check. Do not use this capture to judge the newer axis hold or camera bridge.

The original `nwmain.exe` available during this handoff matched the SHA-256 in section 4. The screenshot and raw session are separate evidence. The scene showed an exterior street, an apparent cut through nearby architecture and exposed dark regions. The owner's confirmation that the eye was inside an exterior building wall is important. The image alone cannot tell which collision shape crossed first or which logged frame produced it.

### B. Owner-supplied ARCH4 evidence

The values below were supplied as verified final cumulative samples. They were not independently extracted from an ARCH4 raw file during this handoff.

| Metric | Value | Interpretation |
| --- | ---: | --- |
| HostUpdate | 3,110 | Observed host updates |
| OwnerAccepted | 3,040 | Intermediate owner gate passed, about 97.75% |
| OwnerInactive | 70 | Accounts for the remaining 70 updates in the supplied sample |
| Active-action failures / PathMiss / CaptureFault | 0 / 0 / 0 | No reported failures in those categories |
| StepScope / MatchedLine | 3,040 / 3,040 | Scope and matching query reached |
| ScheduledLine | 3,035 | Five fewer than matched. The supplied subset cannot explain those five. |
| ShadowNoWindow | 3,035 | Every reported scheduled shadow evaluation lacked the special stop window |
| ClientOverlapBlocked | 4 | Client-side filtering occurred |
| NativeBlockedSlideBracket / SlideSelected | 52 / 0 | Contact-based selection did not complete. Ordinary axis selection is separate. |
| AiConfirmed / PredictionInstallInvoked | 0 / 0 | No confirmed RC3 host intervention or prediction installation in these counters |

Camera replay recorded **5,855 publications** with **564 Desired, 5,291 Unknown, zero Limited and zero Blocked**. Unknown was about 90.4%. The retained reference stopped advancing at frame **1264**. At frame **6523**, history was still `reference_unverified` with three local contacts and lost local evidence. The difference is 5,259 frame numbers, not a count of consecutive recorded trials or a duration in seconds. Three contacts do not establish coverage between the old and new eye.

The change from HF1 to ARCH4 establishes much better reachability in these sessions. The captures are different lengths and scenarios. They do not establish a controlled improvement in visible collision or the frequency of jitter.

### C. ARCH5 evidence and what is missing

Prior Windows qualification covered managed and NativeAOT contact checks, startup configurations, scene checks, native trampoline and callback checks, installer verification, tamper refusal, rollback and archive round trip. Runtime runs [49698619755](https://github.com/Hyperbog/cx/actions/runs/49698619755) and [49698619674](https://github.com/Hyperbog/cx/actions/runs/49698619674) are recorded in the candidate documents. Packaging has its own run above.

A later upload named `cx.log` was mentioned in conversation. Only the HF1 file was available in the handoff workspace. The installed ARCH5 DLL, merged settings, menu readiness, in-game slide quality, clipping, bridge counts and actual hover behavior remain unverified. The user may already have performed a session. Look for it before asking for another one.

<a id="handoff-4"></a>

## 4. Identify the installation before interpreting a log

These are SHA-256 digests of **specific original files**. They are not wildcard approvals for replacements. Use the inner archive only after verifying the original wrapper and contents. Compare rebuilds against their own successful run, manifest and digest.

| File | SHA-256 |
| --- | --- |
| Original Windows `nwmain.exe` | `3b7cb1252e0edb2ce22d7971f333aade027039ae30a45b4bc64732c3e6bec73a` |
| Baseline companion installation's `version.dll` from staging manifest | `d5e7355ca919a549b58c7e587db484a5b9c4d5e092a0ccfc51af43f3abcef138` |
| HF1 `version.dll` | `42d71ee5467f3cfb37e581e4a797f7a41b6cc4d66851663f32098250144dd3f7` |
| ARCH4 `version.dll` | `6db3ec5624d28d66ad9a02626b13a7c258ca5e6c9dc9d7df4f20b61e85a6cec4` |
| Original ARCH5 GitHub wrapper ZIP | `63f05bf32f34859d52d385f0904e8b077f7f47591e099762e25d897733d1bc6a` |
| Inner `NWN-EE-First-Person-v1.0-RC3-ARCH5-4d29841f.zip` | `9e9bd00bb80774d9f268a807696c81c2acbf138efd64289b71fd2ad6bb6a0ed8` |
| Original ARCH5 `version.dll` | `2887bc6d030892749d6701464f247a622ce85bfcb0b70d5af97109fc7bd7dc92` |

[Original artifact 16955797409](https://github.com/Hyperbog/cx/actions/runs/49702455520/artifacts/16955797409) may expire or require access. Verify against the successful run and `candidate-archive-sha256.txt`. A local checksum file alone does not authenticate the package. The build was not independently security-certified. Do not disable security software.

From PowerShell, use the actual directory containing the game's executable and loaded DLL. Do not assume a default Steam path. When triaging a session, keep the hash from the time of that session. A hash taken after rollback can identify a different build.

```powershell
$GameBin = Read-Host 'Full game directory containing nwmain.exe'
$Log = Read-Host 'Full path to the saved session log'
Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $GameBin 'nwmain.exe')
Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $GameBin 'version.dll')
Get-FileHash -Algorithm SHA256 -LiteralPath $Log
Select-String -LiteralPath $Log -SimpleMatch -Pattern 'NWNCX:EE build','[efp-rc3]','[cbms]' |
    Select-Object -First 20
```

When installation is actually needed, follow [the package instructions](../release-arch5-validation.md). Close the game and its server, back up saves and the active `cx.cfg`, verify the inventory, use the package's `WCS-Install.ps1` in Verify mode with the actual game bin, and verify the original installed DLL against a known build before replacing it. Never approve an unknown file simply by copying its hash into `-ExpectedInstalledSha256`. Preserve the extracted package and source-specific backup. Rollback restores the actual prior DLL, which may be ARCH4 rather than HF1. Restore the settings separately. Do not use historical scripts interchangeably.

These are the eight [ARCH5 activation keys](../../tools/wcs-arch5-candidate/RC3-activation.cfg). Merge into the existing settings file while the game is closed. Preserve unrelated settings and resolve duplicates. Use the path reported at startup. Avoid uploading full configurations containing unrelated personal information.

```ini
driving.enabled=true
driving.jumppreview=true
efpmove.hoststop=true
efpmove.wallstop=true
efpmove.hostwall=true
efpmove.hostreconcile=false
cbms.enabled=true
efpmove.geometryreview=false
```

`hostwall=true` enables prerequisites for observation. `Rc3EnforcementQualified` is fixed false. Existing client filters and the older release-stop mechanism have their own behavior. The disabled RC3 veto does not mean every existing stop mechanism is disabled. `geometryreview=false` is the packaged setting. The independent ARCH5 inventory and replay are distinct from the optional detailed geometry capture.

Look for both readiness messages in the startup log.

```text
[efp-rc3] active action observation only, host veto and reconciliation disabled
[cbms] single-player native rate candidate ready
```

Distinguish `live host tile corroboration prepared` from `live tile binding unavailable; prior receipt only`. Record missing hooks, unsupported builds, failed checks and fallback messages. `host step unavailable` or `incomplete hooks; native rates retained` means the corresponding test path lacks readiness. Inspect the menu log first. Check that the actual view is driving first person with the cursor captured, with a loaded local player outside dialogue or free camera. A ready hook at the menu cannot establish that it ran during the test.

<a id="handoff-5"></a>

## 5. One-session analysis runbook

Keep an unmodified private original for each launch after closing the game. Use descriptive copies such as `ARCH5-facade-left-session01.log`. Never concatenate launches or use a historical fixture from `tools/live/step_guard_fixtures` as gameplay evidence. Record the local timezone for symptom timestamps. The tools below run from the repository root and read the log offline.

```sh
python3 tools/live/rc3_qualification.py "path/to/one-session.log"
python3 tools/live/arch5_slide.py "path/to/one-session.log"
```

On Windows use `py -3` or an installed Python 3 interpreter. The ARCH5 package ships copies at its root. Use the checked-in readers as the reproducible reference. A previous standalone HTML helper was a local convenience and is not required. Do not rely on temporary chat download links.

| Marker | Read it as | Common mistake |
| --- | --- | --- |
| `NWNCX:EE build` | One launch identity, checked against source, DLL, manifest and timestamps | Assuming a filename or newest package proves which DLL loaded |
| `[efp-rc3-qualification] cumulative` | Interlocked snapshots. Take the last complete stable row. Compare deltas only within one monotonic session. | Summing repeated totals, treating a missing field as zero, or calling the final sample the final game frame |
| `[arch5-slide]` | Short per-input bursts with a tick and event type | Treating sparse event rows as continuous frame capture |
| `[wcs-eye-replay]` | Sampled trial and cumulative simulated outcomes, bridge attempts and rejoins | Reporting a simulated limit as an actual change to the rendered camera |
| `[wcs-motion-view]` | Frame, epoch, status, history, reference frame, local contacts, evidence loss, publication and rejection counts | Equating a published view with verified clearance |
| Actual hover or nameplate shown | Needs a witnessed test or correlated UI evidence | Treating a successful synthetic occlusion fixture or generic tooltip marker as proof that the visible name came from that pick |

The cumulative stream starts after host updates and is limited to 120 rows at least 5,000 ms apart. Later gameplay may be outside the summary window. The reader rejects malformed counters, mixed schemas and decreasing values. Check for multiple startup lines as well. Some zero values are omitted in printed output. Inspect the original row for field presence. If the reader reports no slide decisions, mark the trace **NOT EXERCISED** or missing. Determine whether no filtered decision triggered capture or whether the session/build is wrong.

### Read the host funnel in order

1. Compare `HostUpdate` with `OwnerOrQueueMiss + PathMiss + StepScope + CaptureFault`. Counts are read separately. A transient nonzero residual can reflect a sample straddling an update. Check the next stable row before diagnosing lost events.
2. Inspect owner subreasons first, then active-action failures, `ScopeChanged`, path failures, `MatchedLine`, `LineShapeMiss`, native clear or blocked, chord/owner mismatch, foreign thread and schedule misses. `OwnerAccepted` is an intermediate success. Never add it to `StepScope` as a disjoint bucket.
3. A scheduled native-clear chord can enter the shadow review. Inspect receipts and inventory separately as described in section 8. A native-blocked slide candidate is a different population. Do not divide all blocked brackets by scheduled clear lines as a success rate.
4. In the observation candidate check `ClientVetoReturned`, `LiveVetoReturned`, `VetoReceipt`, `AiConfirmed`, `PredictionInstallInvoked` and `PredictionInstallReadback`. Unexpected nonzero intervention counters warrant a stop and build/configuration investigation. Check overlap-specific intervention fields too. `ClientOverlapBlocked` is a separate input-filter observation.
5. Compare `ReviewStarted` with all completed `Review…` outcomes plus `ReviewInterrupted`. Inspect the first incompatible condition before interpreting travel. Each comparison describes one host update. Predictions can span updates.

### Meaning of prediction outcomes

Source of truth is [Rc3PredictionReview.cs](../../managed/Services/WorldCollision/Rc3PredictionReview.cs) plus the surrounding [review fences](../../managed/Services/WorldCollision/EmbeddedHostDriveTrace.Rc3Qualification.cs).

| Outcomes | What to do with them |
| --- | --- |
| Missing, Stale, Invalid, Interrupted | Establish prediction availability, identity, mutation, schedule and lifetime before comparing endpoints. |
| DifferentFloor, DifferentRoot | The proposed and observed moves do not share the required origin or vertical context. Preserve this distinction. |
| MultipleLegs, StationaryPlan | No single moving goal for a direct endpoint comparison. Read the raw legs. |
| Refused, MovedOnRefusal | Native refusal with zero displacement versus displacement despite refusal. Result 3 alone does not establish a stationary actor. |
| NoTravel, Endpoint, Partial, Beyond, Redirected | Compare the observed displacement to the matching single goal. Partial travel may be expected within one update. Inspect consecutive rows. |

An input ID associates records in time. It does not prove packet receipt, command delivery, generation ownership or that the comparison caused an observed correction.

<a id="handoff-6"></a>

## 6. Host ownership and native movement

The mod is an optional client extender. The supported local single-player executable also contains an embedded host. Client intent, predicted path, the host's actual update, interpolated presentation and render publication occur at different times. Do not assume a remote multiplayer server shares this implementation.

### Why HF1 reached zero scopes

The earlier check used a pending queue head to validate the executing action. Documented native lifetime evidence shows the queue wrapper is detached before the action executes. A pending abort head and an active drive action answer different questions. This is a credible historical defect. The combined HF1 counter cannot identify the exact number of misses caused by it.

These are historical **relative virtual addresses** documented for the specified executable. They are navigation references for source review. They were not re-derived from a fresh disassembly for this handoff and must not be assumed portable.

| RVA | Documented operation |
| --- | --- |
| `0x4AC010` | `CNWSObject::RunActions` |
| `0x4AC062` | Remove the pending head wrapper |
| `0x4AC08A` | Store the active action, documented at actor offset `0x240` |
| `0x4ACE59` / `0x4ACE5C` | Prepare the active action argument and call `AIActionDrive` |
| `0x4AD009` / `0x4AD05D` | Clear active action and later reinsert a continuation when applicable |
| `0x452CBE` | Abort receiver selects the pending head |
| `0x3D4750` / `0x3D49D2` | Ordinary `DriveUpdateLocation` and its virtual line query with a refusal branch |

The active-action observer compares the synchronous argument and active field, takes bounded copies of drive fields and revalidates the active field, ownership, mutation and path. The ordinary query is called once and its result is preserved. A repeated pointer can be reused. A serial identifies an observation. Neither provides proof of object generation or complete writer coverage.

### Source traversal

Read the full relevant implementations. The partial class spans 13 files at the checkpoint. Start in `managed/Services/WorldCollision/`.

- [EmbeddedHostDriveTrace.cs](../../managed/Services/WorldCollision/EmbeddedHostDriveTrace.cs) establishes local input and host observations. Follow `.Command`, `.Delivery`, `.Drain`, `.Lifetime`, `.QueueInsertion` and `.ReleaseStop` for input ownership, scheduling, invalidation and existing stop behavior.
- [EmbeddedHostDriveTrace.Rc3.cs](../../managed/Services/WorldCollision/EmbeddedHostDriveTrace.Rc3.cs) contains `OwnerStatus`, step capture and the native query boundary. Inspect `.Rc3Schedule`, `Rc3ScheduleState` and `Rc3HostStepPolicy`. Check controller epoch, actor/area identity, live server mapping, thread, path, mutation, root and query shape together.
- `.Rc3Qualification` and `.Arch5` describe new evidence. `.Coordinated` has separate detailed capture limits. `.Cbms` owns the single-player rate integration. Read [EmbeddedDriveWindows.cs](../../managed/Framework/Engine/EmbeddedDriveWindows.cs), [HostQueueCopyReader.cs](../../managed/Framework/HostQueueCopyReader.cs), engine layouts and [the build map](../../managed/Framework/Builds/8193.37-17.tsv) before making native claims.
- Revisit [native audit](../efp-6e3d-native-executable-audit.md), [action lifetime](../efp-6e3d1-host-action-lifetime.md), [queue layout](../efp-6e3d4-native-queue-layout.md), [movement effects](../efp-6e3e1-movement-effect-feasibility.md) and [saved-state reconstruction](../efp-6e3e7-saved-state-reconstruction.md). Distinguish historical analysis from code that runs today.

**Authority boundary.** Ordinary drive observation does not cover every writer, teleport, transition, path rebuild, recovery, jump, animation displacement or correction. Before any future veto, prove current ownership, association to the exact requested step, valid geometry for the interval, native refusal semantics, escape from overlap and the actual resulting displacement. Before any prediction replacement, separately prove command association, writer coverage, path generation, lifetime, update ordering and safe invalidation. These proofs remain open. Do not relax a safety fence to increase a counter.

<a id="handoff-7"></a>

## 7. Priority A | Restore smooth wall sliding

### Current decision path

In `managed/Services/Camera/` follow [CameraDriveService.cs](../../managed/Services/Camera/CameraDriveService.cs) from `M11Filter` through `M11InputProbe` into [GroundInputPolicy.cs](../../managed/Services/Camera/GroundInputPolicy.cs) and [StepGuardService.cs](../../managed/Services/Camera/StepGuardService.cs). Check the downstream step, stop and send paths as well as the selector. The outer client application and internal callback objects are distinct. Keep the existing context check.

- The probe scope binds the module, area, area ID, actor ID, path, actual and desired origins, radius and height for a single decision. The input probe combines the native responses for relevant origins. Unknown results preserve native handling. Don't carry a clearance result between decisions.
- ARCH4 reconsidered the full request each update. ARCH5 `GroundInputContinuity.Select` prefers the previous ordinary `Axis` for up to **80 ms**, with a fresh probe. Continuity requires matching forward/side values, monotonic time, a gap no greater than **150 ms** and squared heading difference at most **0.0001**. This is a comparison of heading vectors. It is not 0.0001 degrees. A retained axis that blocks is excluded from a repeated component probe. Unknown returns native fallback.
- When evaluating afresh, a clear full request yields `Requested`. A blocked diagonal can first try a contact slide, then the requested forward component and then the requested side component where eligible. When no supported component passes, it can yield `Stopped`. Unknown and invalid data require separate handling. A stopped continuous input needs a second clear full result to resume. Reversal, changed keys, owner change, invalid scope and heading changes deserve explicit tests.
- `ContactTangent` and `Axis` can produce the same digital axes with different provenance. Only `Axis` gets the 80 ms retention in this implementation. An unchanging output with a changed kind is different from an output reversal. Inspect both. A kind switch alone is not a jitter measurement.
- `TryRc3SlideInput` checks readiness and excludes airborne movement. It demands current player, area, path, root equal to desired, no server path or correction, valid dimensions and current schedule. Candidate selection and final native step probes are separate. `NativeBlockedSlideBracket`, `SlideCandidate` and `SlideSelected` are different stages. A zero `SlideSelected` cannot tell you whether the ordinary component branch slid.
- [Rc3SlidePolicy.cs](../../managed/Services/WorldCollision/Rc3SlidePolicy.cs) and [Rc3NativeTangentPolicy.cs](../../managed/Services/WorldCollision/Rc3NativeTangentPolicy.cs) separate geometric preference from digital feasibility. The supported drive channel lacks an independently encoded arbitrary analog movement vector. For a unit normal n, the geometric tangent of v is v − (v·n)n. Normalizing the result can change speed. Neither the projected direction nor its magnitude is automatically representable. Preserve facing and input intent. See [native vector feasibility](../release-rc3d2-native-vector-feasibility.md).

### How to diagnose an episode

[EmbeddedHostDriveTrace.Arch5.cs](../../managed/Services/WorldCollision/EmbeddedHostDriveTrace.Arch5.cs) starts a burst on an eligible axis, tangent or stopped decision. It records up to 24 input decisions per burst, spaces starts by at least 3,000 ms and caps the stream at 512 **event rows** across the session. A burst may run out before the most interesting event. Start a short reproduction early. Do not infer pre-trigger motion from the first captured decision.

| Event | Fields to retain |
| --- | --- |
| `decision` | tick, input, wish, chosen, kind, client root, desired, correction, animation |
| `attempt` | input, heading, sequence and flags. These are local send attempts. |
| `return` | sent stamp change, root, desired, correction, animation, prediction validity and count, first and second points |
| `host` | associated input, host call, native result, start, end and comparison |

1. Inspect consecutive IDs within a burst. Keep all attempts, returns and host events. The summary reader prints the last return and selected fields. Go back to raw lines for the full sequence. Do not zip events together solely by row order.
2. Separate stable wish and stable heading from active turning. Use the heading available on send attempts. Missing wire samples leave heading stability uncertain. A quantized wire heading and the local input basis need not be identical.
3. Flag A → B → A **chosen axes** with unchanged wish over three consecutive IDs and gaps of 0–150 ms per pair. Record kind, time since the last change and whether variation clusters near 80 ms. This is an analysis heuristic, not a verdict. The checked-in reader counts transitions, so inspect triples separately.
4. For each eligible host event compute XY displacement as end minus start. Retain Z separately. Compare with successive client roots and desired positions, flags, correction timers and animation. Where a measured facade normal is reliable, decompose host movement parallel and perpendicular to the wall. Do not invent a normal. Normalize by elapsed time only for comparable nonzero intervals. Compare against free movement at the same gait.
5. Separate wall contact, sustained slide, edge release, reversal, corner and overlap recovery. A single change at an edge is desirable. A repeated inward/parallel cycle along a flat uninterrupted section is a candidate failure. Correlate with the owner's timestamp or clip before assigning visible jitter.

| Hypothesis | Finding that would support it | Finding that redirects the investigation |
| --- | --- | --- |
| Full request is repeatedly reintroduced | Stable held input and heading, repeated requested/axis changes, changing commands, intermittent refusal or loss of parallel travel | Steady commands and smooth host displacement during the symptom |
| Contact and ordinary component selection alternate | Repeated changes in chosen axes coincide with tangent/axis transitions | Only the kind changes, the chosen axes and travel remain stable |
| Continuity is expiring during minor view changes | Gaps or basis changes align with restarts, fixed-view control is smooth | The same cycle occurs at fixed heading and within the hold |
| Prediction and actual motion disagree | Consistent predicted travel on comparable roots followed by refusal or redirection, correction changes and visible snap | Most samples are stale, on another floor or have multiple legs. Better association is needed. |
| Presentation jitters while motion is sound | Stable measured travel and commands, visible stutter aligned with animation, eye motion or frame time | Host displacement itself repeatedly stops or reverses |

If the selection mechanism is implicated, prefer a small contact-state change with fresh native checks, immediate retreat and a tested release rule. Characterize the existing hold before changing duration or extending it to tangents. If movement is sound, look at the animation and camera layers first. Avoid smoothing through a real obstruction or artificially correcting positions.

<a id="handoff-8"></a>

## 8. Priority B | Body and equipment collision

### The missing-window distinction

[ReleaseWallGuard.cs](../../managed/Services/WorldCollision/ReleaseWallGuard.cs), [Rc3ContactExchange.cs](../../managed/Services/WorldCollision/Rc3ContactExchange.cs) and the RC3 host observer implement two related evidence paths.

**Stop receipt.** A corroborated non-overlap stop can produce a specific contact record. It requires the current sample, verified face, compatible desired and actual root, active input, matching owner, schedule and pose. `PublishRc3Window` uses that record. A native-blocked slide bracket can be an alternative to stopping and need not call `NoteStop`. Overlap stops revoke the receipt. A new input, camera publication, controller change, path advancement or installation can also invalidate evidence.

**Independent inventory.** ARCH5 copies a bounded numeric observation for the active client input separately from the stop record. `ObserveInput` and `ReviewInventory` let a scheduled native-clear host chord be compared with sampled body boxes, attachment boxes, eye and nearby faces. A useful sample can exist when no qualifying stop occurred. It feeds diagnostics only.

This explains why a missing stop window can be expected. It cannot retrospectively identify the cause of all 3,035 missing windows. There are no per-event ARCH4 records here to do that.

| Question | Read these groups together | Next investigation |
| --- | --- | --- |
| Was there ever a qualifying receipt? | `ReceiptAbsent`, `ReceiptStale`, `ReceiptPublished`, `ReceiptRevoked` | Inspect stop eligibility, publication order and invalidation. Publication attempts can repeat. Avoid one-to-one arithmetic against lines. |
| Did a matching window survive? | `ShadowNoWindow`, `ShadowRootMismatch`, `ShadowFacingMismatch`, `ShadowContact`, `ShadowUnmatched` | Separate absence from identity mismatch and a valid but nonmatching face. |
| Was the sampled inventory copied? | `InventoryAbsent`, `InventoryChanged`, `InventoryCopied`, `InventoryFault` | Inspect client capture, actor, area, current pose and attachment revision. |
| Could the host compare it? | `InventoryMissing`, `InventoryExpired`, `InventoryRoot`, `InventoryFacing`, `InventoryBudget`, `InventoryInvalid`, `InventoryTested` | Find the earliest failed check. Do not weaken exact owner, root, facing or timing checks just to increase tests. |
| Which component had evidence? | `DirectObserved/Contact`, `ComposedObserved/Contact`, `IndependentObserved/Contact`, `EyeObserved/Contact` | Each name expands to two counters, for example `EyeObserved` and `EyeContact`. Use component-specific denominators. Categories can overlap. |

The current review requires age **under 100 ms**, identical root and facing, a compatible schedule and valid geometry. The work test rejects more than **1,344** face-by-shape combinations using `faces × (primary boxes + independent boxes + 1)`. Up to eight independently sampled attachment boxes have a separate capture budget. A slot can be absent or omitted. Independent topology cannot reliably distinguish sword, shield, cloak or another attachment without provenance.

### Separate the physical questions

1. **Body.** Identify the actual obstacle and its representation. Compare native walkability and personal space, primary walkmesh surfaces, rendered facade, current skeleton and animation. Include feet, shoulders, turn-in-place and attack reach. A translation sweep of a frozen pose cannot alone prove clearance during rotation or articulation.
2. **Equipment.** Compare identical movement unarmed, with a long weapon and with a shield. Identify attachment ownership, revision, pose, equipped slot and transform. Preserve reach, combat results and timing. Consider presentation changes only if the problem is demonstrably visual and the owner accepts the tradeoff. A sword touching a wall should not automatically expand the player's navigation footprint.
3. **Overlap.** Starting clear and starting in penetration are separate tests. Preserve escape and tangential relief. Avoid a rule that refuses every move until the already-overlapping character is clear. At a corner, relief relative to one face must not create deeper penetration through another. Test standing still, backing out, both tangents, turning and edge release.
4. **Surface quality.** A missing pose, absent primary face, unsupported direction, dynamic obstacle, partial capture or exhausted budget is incomplete evidence. Rendered triangles may be decorative, cut out, invisible to physics or absent from the sampled cells. An empty result is not proof of physical clearance. Identify the asset and face before changing the policy.

Read [BodyBoxSweep](../../managed/Services/WorldCollision/BodyBoxSweep.cs), [overlap policy](../../managed/Services/WorldCollision/Rc3OverlapPolicy.cs), [directional slide reference](../../managed/Services/WorldCollision/DeclaredDirectionalSlideReference.cs), [overlap recovery reference](../../managed/Services/WorldCollision/DeclaredOverlapRecoveryReference.cs), [original asset qualification](../efp-6e5-4e-original-asset-qualification.md), [offline regression](../efp-6e5-4f3-final-offline-regression.md), [live host contact](../release-rc3b5-live-host-contact.md) and [integrated qualification](../release-rc3b6-integrated-qualification.md). Reuse the existing fixtures and distinguish a pure reference calculation from a live authority decision.

<a id="handoff-9"></a>

## 9. Priority B | Camera clearance and safe recovery

A legal root can leave the eye inside or beyond an exterior wall. Even a clear eye point can have a near plane intersecting a surface. Account for the desired animated eye, the previous verified pose, rotation, projection, near-plane extent and the path connecting poses. Preserve jump and attack framing, camera mode transitions and existing first-person body visibility.

Read [CameraService](../../managed/Services/Camera/CameraService.cs), [FirstPersonWorldGuard](../../managed/Services/Camera/FirstPersonWorldGuard.cs), [FirstPersonVisibility](../../managed/Services/Camera/FirstPersonVisibility.cs) and [AnimationCameraMotion](../../managed/Services/Camera/AnimationCameraMotion.cs). Then trace [CameraMotionReview](../../managed/Services/WorldCollision/CameraMotionReview.cs), [CameraPoseHistory](../../managed/Services/WorldCollision/CameraPoseHistory.cs), [CameraEyeReplay](../../managed/Services/WorldCollision/CameraEyeReplay.cs), [CameraWorldGeometry](../../managed/Services/WorldCollision/CameraWorldGeometry.cs), `CameraMotionWindow` and `CameraEnvelope` to the actual published view. Existing live camera behavior and the added replay simulation are distinct.

### Why an unknown result can persist

A local snapshot near today's eye may no longer contain the old clear reference. Clearing today's endpoint alone cannot tell which side of an intervening wall it is on. After a gap or ownership change the replay cannot simply infer a path. It needs a verified seed or a covered bridge. This can explain persistent uncertainty. The ARCH4 totals do not prove the entire mechanism for that particular scene.

ARCH5 can attempt a secondary capture while replay needs a seed, history is `reference_unverified` and an old reference for the same identity exists. Bridge travel squared must be at most 16, corresponding to four world units. Attempts are spaced at least 250 ms apart. A valid rejoin requires compatible ownership, frame, tick, desired pose, nonempty captured geometry, both endpoints clear and a fully covered clear bridge. The simulation may rejoin. Real history, camera publication and movement receive no new authority from this result.

For a reported incident, make a time series of frame, epoch, view status, history, reference frame, local contacts, lost evidence, trial result and work, bridge attempts and rejoins. Pair by frame and owner where actually available. Note missing rows. Record before approach, contact, turn, retreat and reacquisition.

- **No attempts** can indicate no retained reference, wrong owner, distance, throttle or no eligible seed request. Check prerequisites before adding more capture.
- **Attempts without rejoin** can indicate insufficient coverage, blocked travel, stale evidence or rejected identity. A blocked bridge is a correct refusal. Identify the failure reason.
- **Rejoins followed by repeated loss** suggest an investigation of window motion, publication order, changing pose or stale ownership.
- **A desired or limited trial while the rendered eye clips** requires tracing actual publication and the final view. A simulated outcome is insufficient for acceptance.

Keep the last verified side of the wall. Do not reset it merely because the current eye looks clear. A genuine teleport or area change needs an explicit ownership transition and a safe fresh seed. Before considering a live constraint, show complete relevant spatial coverage, bounded work, stable ownership, a valid final publication point and safe behavior for lost evidence. Avoid feeding camera correction into movement. Record frame time and pressure on geometry budgets.

<a id="handoff-10"></a>

## 10. Priority C | Through-wall names and first-person feedback

Investigate independently of grounded movement. Reproduce standing still. Test an NPC and a chest behind an opaque building, then the same targets unobstructed, through an actual opening and behind a closed door. Keep Tab and forced targeting off for the first pass.

### Trace one pixel from input to display

1. [MouseLookService.cs](../../managed/Services/Camera/MouseLookService.cs) wraps `OnPickHostile` and `OnPickNonHostile`. `TargetFire.OverridePick` can return before the synchronous thread-local `FeedbackPick` scope. Both wrappers decrement depth in a finally block. Check which path ran.
2. The documented supplied scene segment calls are at RVAs `0x6EB523` and `0x6EC1DF`. The camera pixel arms are at `0x6EB546` and `0x6EC202`. Follow [CameraSlots.cs](../../managed/Alloy/Seam/CameraSlots.cs), [SeamHit.cs](../../managed/Alloy/Seam/SeamHit.cs), [HitTestService.cs](../../managed/Alloy/Db/HitTestService.cs) and [HitTest.cs](../../managed/Alloy/Db/HitTest.cs). Do not assume that every visible name follows the same arm.
3. `HitQuery.Pick` defaults to a box-oriented object pick with static placeables disabled. Ordinary static processing can shorten a segment before object selection. Inspect the actual query flags and segment. Expanded boxes, static filtering, starting at a near plane, and one-sided triangle tests can all affect a winner.
4. ARCH5 tests an object hit only inside the feedback scope for box-only world object picking. The world scene, valid matching perspective camera, followed tracked body and `CameraService.DrivingWorldPick` gate matter. Check driving mode, active first person, action input, free camera and NPC dialogue. A supplied segment can have no explicit pixel camera.
5. `HitTest.WorldPickOccluded` retests the winning part against an unexpanded box when possible. A margin-only selection can use the closest point on the part. It checks from the camera eye to the selected endpoint, queries the grid, filters opaque visible static mesh candidates and tests strict interior crossings in both directions because normal triangle picking rejects one winding. A confirmed crossing returns `HitKind.None` before filling the object record. A bounding box alone must never seal an open doorway.
6. Check the display consumer. [TooltipProbe.cs](../../managed/Alloy/Db/TooltipProbe.cs) observes a general GUI tooltip funnel. [TabTargetService.cs](../../managed/Services/Camera/TabTargetService.cs) can call `MouseOver(1)` independently. Inspect `managed/Services/Nameplate/` for display lifetime and other plate sources. If the world pick already returns none, investigate stale or independently displayed plates before broadening occluder rules.

### What could still fail

The specific static filter omits or can miss dynamic doors, merged parts, partially faded surfaces, materials with transparency hints, water, disabled subtrees, absent grid entries, unsuitable meshes and non-rigid geometry. These are investigation leads. Do not turn every one into an opaque occluder. Distinguish a window opening, transparent glass, an opaque door leaf and a decorative facade. An eye already beyond the wall can correctly see the target from the wrong side.

If further tracing is justified, prefer one bounded event at selection change with a frame, caller, scope/gate reason, scene and camera identity, segment origin, eye, target part and endpoint, blocker candidate count, decisive filter or triangle hit, final pick and observed display path. Use local identifiers. Avoid recording chat, player names or tooltip text. ARCH5 does not promise this complete event. State missing evidence explicitly.

[HitTest.SelfCheck.cs](../../managed/Alloy/Db/HitTest.SelfCheck.cs) contains synthetic cases for visible props, intervening geometry, reversed winding, openings, invisible walls and geometry beyond the target. Extend a failing case before changing live behavior. The same feedback decision can affect ordinary clicks. Check hover and click separately. Leave global floor, GUI, inventory, scripted actions and unrelated Tab policy intact.

<a id="handoff-11"></a>

## 11. The shortest useful gameplay comparison

Use existing evidence first. When a fresh run is necessary, use a disposable local save in a reproducible exterior area. Prefer the owner’s known problem facade. Keep save, character, race, class, stats, gait, gear, wall, route, camera settings, FOV, resolution and relevant renderer settings consistent. Record intentional changes. Do not insist on reinstalling an old build if no safe verified rollback set exists. A single well-identified ARCH5 session can still establish current behavior.

**First request if evidence is missing.** Ask for one complete, uniquely named ARCH5 log or zipped log, the installed `version.dll` SHA-256 from that run, the area and gear, and rough symptom times. Ask whether sliding felt smoother, unchanged or worse and which of body, gear, camera or hover was visibly wrong. A short synchronized clip is especially useful for jitter and nameplates. Request only what is missing. Do not request the whole game installation. Do not presume the owner can run a debugger.

### Order of operations

1. Verify build and configuration, launch to menu, inspect readiness, load the save, enter driving first person. Start with ordinary free travel. Note a clock time and input sequence for alignment.
2. **Prioritize the facade early** while trace rows remain. Approach a long flat section at a fixed angle. Hold forward plus left for several seconds without moving the mouse. Continue past the edge. Reset at a known spot and repeat with forward plus right. Leave more than three seconds between burst starts. A gap does not guarantee a new burst if the old one is unfinished.
3. Repeat with mild deliberate yaw. Press straight into the wall, release, reverse and retreat. Turn an outside corner, enter an inside corner and back away. If a natural partial overlap occurs, record whether motion deeper in and motion out behave differently. Do not force an unsafe overlap or corrupt a save.
4. Separate body, eye and gear. Try the same approach and a rotation with a long weapon and shield, then a low-gear control if practical. Observe shoulders, feet, weapon, shield, any view into the building and any running-in-place animation. A third-person comparison can help identify the body but changes the view path. Mark it separately.
5. From a safe eye, hover stationary NPC and chest targets in the visible and obstructed cases below. Pan off the target and behind the wall. Time any lingering name. Repeat close to the wall. Check an ordinary click only on a safe target. Test Tab separately.
6. Exercise normal walk/run, jump and landing, a safe attack animation, camera switch, ground selection, inventory drag, dialogue and an area transition. Record any loss of control, changes in animation timing or frame-time spikes. Stop for a crash, severe jitter, persistent trapping or loss of control.
7. Close the game before copying the full log. Save one file per launch. If a comparison is warranted, repeat the same case on a verified baseline. If the cap was exhausted, request a shorter isolated session only when necessary.

| Case | Expected result | Evidence that matters |
| --- | --- | --- |
| Straight open ground | Existing speed and animation preserved | Gait, root travel, correction, CBMS readiness |
| Sustained diagonal both directions | Stable travel along wall with no repeated idle cycle | Keys, yaw, chosen command, host XY and witnessed motion |
| Edge, corner, reversal, retreat | Prompt release, no inward snap, no sticky hold or trap | Sequence immediately before and after geometry changes |
| Body near a facade and narrow door | No visible body crossing or excessive stand-off, doorway remains traversable | Pose, gear, actual obstacle, inventory coverage |
| Weapon or shield during turn or strike | Presentation stays credible and combat behavior is preserved | Gear controls and attachment evidence |
| Eye beside wall during turn, jump and attack | No reveal beyond the wall or camera shake | Rendered view and corresponding replay/history samples |
| Fully occluded NPC and chest | No ordinary hover name through opaque wall | Actual display path and eye location |
| Targets in front, through open door, window or gap | Correct target remains selectable where visible | Door state, ray, geometry, picking and click result |
| Closed door and wall behind target | Opaque closure blocks the hidden target. A farther wall leaves a nearer visible target alone. | Door pickability and open/closed comparison |
| GUI, inventory, ground, Tab, dialogue, third person, area changes | Existing independent behavior preserved, no stale owner state | Separate controls for each consumer |

Use **PASS** for a witnessed outcome on the intended path, **FAIL** for reproduced bad behavior, **NOT TESTED** for a case not attempted and **NOT EXERCISED** when attempted without the required path or evidence. A visible failure can be real even if the corresponding diagnostic path was not exercised. Report the two judgments separately.

### Copyable session record

```text
Session ID / local time and timezone / log SHA-256
Game build / executable hash / installed DLL hash / package source / manifest
Effective settings / readiness markers / missing prerequisites
Save label / area / landmark / wall orientation / door state
Character profile / gait / gear / view mode / FOV / frame rate
Case / timestamp or range / exact keys / camera motion / expected / observed
Player verdict / diagnostic coverage / first failed or missing check
Input IDs / host calls / frame and epoch / relevant raw lines
Last complete cumulative row / cap reached? / comparison residuals
What this proves / what it cannot prove / next discriminating test
Regressions / stop condition / rollback result if used
```

<a id="handoff-12"></a>

## 12. Repository, tests and release engineering

### What Phase 1 changed

The README now distinguishes Hyperbog’s first-person candidate from upstream releases. Current guidance lives under `docs/first-person/`. Earlier research remains under `docs/` to preserve links. The WCS workflow count went from seven to three. One candidate staging script remains. There are two WCS installer implementations because EFP-5D still depends on the older RC2 installer and test. The retired RC2, HF1 and ARCH4 staging files are accessible in [the pre-consolidation tree](https://github.com/Hyperbog/cx/tree/2cd3a2cf0c173d55282af66f2d1c4da3df76451d). Historical packaging files are not the current build instructions.

| Entry point | Purpose and caution |
| --- | --- |
| [Windows contact validation](../../.github/workflows/wcs-contact-compile.yml) | Path-triggered checks including camera, scene, feedback and movement. This does not distribute a candidate. |
| [ARCH5 candidate](../../.github/workflows/wcs-arch5-candidate.yml) | Main-only package job, installer preflight, shared checks, staging, integrity and artifact upload. Its push filters are packaging-specific. |
| [Shared Windows action](../../.github/actions/wcs-windows/action.yml) | Managed contact, real scene, default and enabled startup, NativeAOT, native build, trampoline and callback tests. Preserve command order and effective flags. |
| [Historical diagnostics](../../.github/workflows/wcs-diagnostics.yml) | Explicit manual selection of pinned camera or legacy host-clearance builds. The latter enables historical host clearance. Neither is the ARCH5 gameplay package. Do not use these profiles to enable live ARCH5 intervention. |
| [Payload checks](../../tools/wcs-packaging/Test-Payload.ps1) | Checks four companion DLL hashes and Windows x64 PE32+ identity before staging. |
| [Stage-Candidate.ps1](../../tools/wcs-arch5-candidate/Stage-Candidate.ps1) | Verifies checked-out source, clean tracked files, qualified runtime tree and an exact list of allowed changes. Retired paths may only disappear. Stages files, tests installer and compares extracted ZIP contents. |
| [Installer](../../tools/wcs-arch5-candidate/WCS-Install.ps1) and [disposable tests](../../tools/wcs-arch5-candidate/Test-Installer.ps1) | Verify the package, original files, source-specific backup, configuration preservation, tamper refusal and rollback. |

The packaging gate is intentionally strict. This handoff adds one documentation path to its enumerated list. **For a future runtime change qualify the new runtime first.** Record the exact SHA and tree, successful CI runs, feature flags and package identity. Update the next candidate’s manifest, inventory, activation, tests, guide and packaging source in a separate reviewable change. Never whitelist gameplay paths to make an old package accept new code. Avoid duplicating entire workflows or issuing an ARCH6 build under an ARCH5 label.

### Regression commands and limits

Use the repository SDK and platform guidance in [BUILDING.md](../../BUILDING.md). The Windows action uses the workflow-pinned .NET 10 SDK and MSVC environment. Run the off-game managed check from the repository root.

```sh
dotnet run --project tools/wcs-contact-check/wcs-contact-check.csproj -c Release
```

For the candidate scene and startup checks use the Windows job's environment. The following PowerShell example stops on a failed process. Use a clean working copy and preserve the separate default and enabled processes.

```powershell
$env:CXContactCapture = 'true'
$env:CXClearancePreview = 'true'
$env:CXEmbeddedHostTrace = 'true'
$env:CXEmbeddedHostClearance = 'false'
$env:CXCameraMotionReview = 'true'
$world = 'tools/wcs-world-check/wcs-world-check.csproj'
dotnet run --project $world -c Release -p:CXContactCapture=true -p:PublishAot=false -p:RuntimeIdentifier=win-x64
if ($LASTEXITCODE -ne 0) { throw 'Scene check failed' }
dotnet run --project $world -c Release -p:PublishAot=false -p:RuntimeIdentifier=win-x64 -- --startup-knobs=default
if ($LASTEXITCODE -ne 0) { throw 'Default startup check failed' }
dotnet run --no-build --project $world -c Release -p:PublishAot=false -p:RuntimeIdentifier=win-x64 -- --startup-knobs=enabled
if ($LASTEXITCODE -ne 0) { throw 'Enabled startup check failed' }
./tools/wcs-arch5-candidate/Test-Installer.ps1 -Package 'tools/wcs-arch5-candidate'
```

For movement regressions start in [GroundInputFixture](../../tools/wcs-contact-check/GroundInputFixture.cs), [ContactSlideFixture](../../tools/wcs-contact-check/ContactSlideFixture.cs), [directional slide](../../tools/wcs-contact-check/DeclaredDirectionalSlideFixture.cs) and [overlap recovery](../../tools/wcs-contact-check/DeclaredOverlapRecoveryFixture.cs). For camera use [CameraHistoryFixture](../../tools/wcs-contact-check/CameraHistoryFixture.cs) and the camera motion fixtures. Check feedback in the full scene host. Add a failing fixture for the specific mechanism where practical. A regression test should fail for the old behavior and pass for the intended change. Include negative cases, invalidation, missing evidence and exit behavior.

**Phase 1 local evidence.** The earlier managed contact suite included 890 ground-input assertions and 191 release-movement assertions. The Linux scene suite reported `FIRST_PERSON_PIXEL_OCCLUSION_PASS` and `WCS_FULL_SCENE_REVIEW_PASS`. Packaging consolidation checked old/new command and environment equivalence, installer fixtures, synthetic payload and ZIP round trips, both historical profiles and refusal of unexpected source or bad payloads. Synthetic files were isolated from production. Windows Actions status for the cleanup commits could not be independently confirmed through the available listing. An empty listing is inconclusive. Check GitHub Actions by SHA. Neither a Linux check nor an off-game Windows run constitutes a gameplay pass.

<a id="handoff-13"></a>

## 13. How to decide what comes next

| Phase | Goal | Exit evidence |
| --- | --- | --- |
| 1 · Complete | Repository consolidation | Current docs, shared validation, qualified staging boundary, historical index and rollback preservation |
| 2 · Next | Qualify the actual ARCH5 installation | Build identity, readiness, owner observations, per-defect evidence and coverage gaps. A missing log leaves runtime conclusions open. |
| 3 · Conditional | Stabilize movement | Demonstrated cause, supported input behavior, smooth sustained movement, prompt edge and retreat release, no regression in ordinary gameplay |
| 4 · Conditional | Close remaining visibility gaps | Identify the actual consumer, pass occluded and visible controls, preserve GUI and interaction behavior |
| 5 · Conditional | Complete body, equipment and camera handling | Component-specific evidence, safe continuity and escape, validated authority for any enforcement, no unrelated gameplay regressions |
| 6 · Later | Release preparation | Repeatable Windows build and archive checks, actual gameplay acceptance, bounded overhead, installation and rollback, accurate release notes |

This order describes the agreed roadmap. Independent static hover investigation can proceed during Phase 2. If ARCH5 already solves a reported symptom, record that result and keep its regression test. Do not introduce a change simply to fill a phase.

### Expected first response from the next engineer

1. Identify the exact source, package and session examined. Separate inspected code, prior test reports, owner testimony and newly verified observations.
2. Give one status per symptom, including separate body, equipment and camera rows. State what the available evidence cannot establish.
3. Show a short ordered trace for a representative episode where possible. Include the strongest competing explanation and the observation that would disprove the preferred one.
4. State whether the next step is a fixture, a bounded additional observation, a scoped implementation change or a specific missing owner capture. Prefer the least invasive option that resolves the uncertainty.
5. List preserved behavior, relevant tests, unverified risks and rollback path. Report any commit SHA and CI state accurately. Do not report a runtime fix until it has been exercised.

**Definition of success for the owner.** They can walk and run naturally along architecture, leave a wall immediately, escape a partial overlap, keep their animated body and equipment credible, and never see beyond a solid facade through the first-person eye. They can see and interact with legitimate targets through openings without names leaking through opaque walls. The movement, jumping, combat and character-specific feel they already like remain intact.
