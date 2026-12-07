# RF-4E.6 — runtime qualification and integration exit gate

Reference baseline 95599ec4c2fffed05651c47c8878357cfb7528f3.
RF-4E.5 CI 47612376962: 40 self-check markers, 6076 explicitly counted
assertions; sparse 2048-triangle regional sweep p95 0.001 ms, 0 B.
That was a single-candidate off-game JIT test, not a full actor frame.

RF-4E.6 measures 16/32/128 parts with 2048/2048/8192 supplied triangles
and 1/64/64 local triangles, respectively. Actor review includes validation,
traversal, ownership checks and narrowphase; partition replacement measures
one explicit shard, excludes delta discovery. Both use 24 measured samples.
The same off-game checks run in Release JIT and a standalone Windows x64
NativeAOT executable; this is NOT execution inside nwmain.exe.
Report distributions and allocation totals separately, do not extrapolate
game FPS. Cold capture, native compose, synchronization, and skinning are
not included. 1 ms / 64 KiB targets remain provisional.

Audit corrections: missing draw bounds, malformed/transform/budget gaps now
refuse actor review, including gaps from the store. Validate direct body
ownership and charge uniqueness and own-object checks to the shared budget.
An own attachment in the obstacle inventory refuses the review rather than
becoming an obstacle. This is still a sampled sphere model and not a
certified skin, attachment topology, or animated trajectory.

## RF-4F integration decision

PRODUCTION NOT ELIGIBLE. ActorRuntimeEligibility always reports hard blockers:
native route/commit/receipt, inventory, mutation/lifetime, posed geometry,
equipment semantics, general escape, and conflicting legacy movement owners.
Neither favorable benchmark values nor a reference escape removes them.

Consolidate remaining integration into three implementation packages, not
a new sequence of geometry-only experiments:

1. Native seam and ownership: inspect verified native client prediction,
   embedded-host drive/recovery, and walk step. Establish command identity
   and ordering, independent actual path receipt, correction/release priority,
   no post-step rewind. Diagnose original stuck state at the existing native
   boundaries. No new position writes without verified single ownership.
2. Native geometry and policy: reconcile world/draw/walkmesh inventory,
   incremental mutation/lifetime events, skin palette/attachment provenance
   and continuous motion bounds. Define body-vs-cosmetic contact and
   non-worsening multi-contact escape; no longest-weapon global radius.
   Measure dense queries plus capture/update costs in the real runtime.
3. Integrate and retire competing legacy correction paths only in proven
   local keyboard scope. Preserve remote/server/jump ownership and existing
   gait/combat semantics. Gate on complete native attestations and a single
   coordinated gameplay regression pass before release packaging.

RF-4G validates the integrated candidate, RF-4H packages accepted production.
No live behavior is changed by this qualification. The root cause remains
a hypothesis, not a finding from an actual native stuck-state trace.
