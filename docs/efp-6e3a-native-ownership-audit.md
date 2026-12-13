# EFP-6E.3A — native ownership and retirement boundary census

Baseline 84a083600927fd5f09d9bf3a84f83dc40f183f1b; EFP-6E.2 offline closure, code qualified at 6f629b3563a75be6b38f5accd08bc420ff2dda8f (run 114). Read-only source audit at baseline; native findings below derive from reopened RF-4F.3 binary audit records, not fresh disassembly. Those records identify Windows 8193.37-17 nwmain.exe SHA256 3b7cb1252e0edb2ce22d7971f333aade027039ae30a45b4bc64732c3e6bec73a. Original executable unavailable in mounted resources. Source search returned no indexed matches; census is targeted, not exhaustive. No new RVA/ABI or hook authorized.

## Managed writer census (actual sites)

| Owner / source | Writes or observation | Limitation |
|---|---|---|
| CameraDriveService 98–179, 263–387 | M11Filter chooses effective axes; zero-step temporarily clears keys; normal step writes facing, drive latch, walk/key slots; explicit AbortDriveControl on applicable stop; restores temporary slots if app unchanged | Existing input policy; abort precedes some Step scopes; cannot infer host delivery |
| CameraDriveService 390–435; EmbeddedHostDriveTrace.Command | BeginClient and BeginCommandBoundary wrap original UpdateDriveMode AFTER input preparation; Finish/Cancel track matched attempt | Not exclusive pre-preparation ownership |
| StepGuardService 183–258 | One-point redirect OR permanent shortening to from; conditional restoration of unchanged redirected value | Native prediction normally installs two points; do not broaden count check mechanically |
| StepGuardService 295–477 | Native walk, identity recheck, mutation veto, restore, queries, desired rewind and SetPosition | Rewind cannot undo cursor, arrival, door or native reconciliation effects; general nonkeyboard guard also exists |
| JumpPositionService 320, 367–385, 437, 597; JumpWalkBridgeService 37–52 | Flight, ground restore and post-walk airborne Z write SetPosition plus DesiredPos; priority 70 bridge wraps StepGuard priority 50 | Separate owner; ground authority must exclude airborne and revoke on launch/landing until revalidated |
| EmbeddedHostDriveTrace 223–301, 386–447 | Motion-review branch observes and forwards host/client calls; alternative CX_EMBEDDED_HOST_CLEARANCE can retire host cache, refuse a leg, alter prediction or line result | Mutually exclusive experimental modes; do not import clearance decisions into motion-review |
| EmbeddedHostDriveTrace.Lifetime / Delivery | Installer entry and successful cursor advance change observed mutation; SetGameObject brackets global controller epoch | Thread-local watched actor only; incomplete hooks, direct writers, missed scope and reuse not attested |

EFP-5B fence is negative authority: equal unbusy stamps allow legacy fallback, including default/default, not a proof of ownership. Permanent shortening is counted under Redirect even when no restore token exists. Preserve all four legacy operations as a group.

## Native producer boundaries (historical binary evidence)

| Boundary (RVA) | Observed native semantics | Retirement status |
|---|---|---|
| UpdateDriveMode 6f26ee / 6f27be; DriveControl 7bf980 | Send attempt before DrivePlayer; sequence increments before conditional send, wraps | Not delivery or stop |
| ReceiveDriveControl 452ec0; AddDriveAction 37e880; AddAction 48cb80 | Receive may clear actions/combat before enqueue; constructor return not readback; continuation reuses wire byte with new node | Need exact action insertion identity and lifetime, not byte |
| AIActionDrive 3b8b60; recovery 3b966a; DriveUpdateLocation 3d4750 | Recovery can commit root before route selection; ordinary line refusal differs from path refusal and door effects | Result 3 not zero movement; result 2 can enqueue continuation |
| Dispatcher 4ace5c / 4ad007–4ad096 | Result 1 retains/reinserts; other returns clean parameters and free node AFTER AI return | Candidate authoritative node retirement, not all actions; fresh proof required |
| AbortDriveControl 452ba0 / 452ccc | Matching action type 0x33 remaining continuation count zeroed; returns success even without match | Current leg can continue; no receipt |
| Client installer 80b0d0; advance 804bf0 | Same-count replacement copies in place; two-point prediction; cursor changes without count decrement | Observed lifetime fence only |
| WalkUpdateLocation 8114d0; helper 811fc0; MoveCreatureToPosition 804840 | Desired, cursor, terrain, interpolation/root and animation/arrival writes | Not pure route query; no trial execution/rewind |
| TerminateClientSidePath 3da7f0; serialization 4ed227; client update 783539–783944 | LUO cache invalidation, sequence and path serialization; incoming zero bypass; installer clear separate from correction timer and root snap | Cache write, idle and zero count not acknowledgment |

Prior records: docs/rf-4f3-native-binary-audit-1.md, -2.md, native-refusal-reconciliation.md, native-path-lifetime.md, host-delivery-audit.md. Existing EmbeddedDriveWindows verifies selected native spans; no dispatcher, abort receiver, serialization or reconciliation retirement adapter currently bound in reviewed delivery/lifetime hooks.

## Current stop evidence and gaps

NativeDrainWindow uses same active key/watch and first stop input, max 1500 ms, no extension. Drain host return is observed within OnAiDrive, before dispatcher cleanup; client QuietLocal requires zero count/drive, equal roots, no locomotion and no takeover, not authoritative reconciliation. ObserveDrainIntent is budget-gated; missing logs unknown. Wire candidate matches recent actor/area/sequence/flags/epoch, not unique command or node. Controller setter epoch invalidates candidates, not outstanding native work. MovementHandoffReference unconditionally retains RouteUnattested, ResidualUnattested and all legacy operations. No live evidence overturns those blockers.

## Next 6E.3B — retirement contract reference

Define immutable scoped ledger for input generation, native attempt, accepted action generation, continuation lineage, abort application, dispatcher retirement, replication emission and client application as distinct edges. All outstanding actions/continuations and correction work must be accounted for; stale, missing, duplicate, ambiguous, reentrant, cross-thread or unsupported evidence refuses. Distinguish revocation from retirement; do not equate timeout, quiet local or sequence with acknowledgment. Reference tests before any new hook: result 2 with continuation, result 3 after recovery, abort no match, same-address node reuse, byte wrap/zero bypass, server takeover, out-of-order and lost evidence. No permission even for a complete synthetic trace. Fresh binary and exact runtime call-site/ABI qualification needed before implementing actual dispatch/abort/replication hooks. No gameplay package. EFP-5D protected.
