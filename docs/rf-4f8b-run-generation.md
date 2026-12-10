# RF-4F.8B — observed run generation and pose invocation

Baseline 2dc33007d7ea37e3a4a08518722990b08970c39b. Queue generation is a monotonically
increasing per-object-slot revision, not a unique ID for each
overlay. Full DbId and step token guard slot reuse. No normal
animation changes: instrumentation is review-build only.

Mutation edges: play requests (including reuse and FadeNow),
insert/remove/give block, queued start, add-in load/unload,
tree rebuild, gate/sync changes, speed ramp, out-of-range advance,
reverse/fade/blend state and actual animation event dispatch.
Conservative false refusals are intentional, including no-op
play requests and events without a mutating handler.

Capture the single-run state at the actual character step start.
Capture the actual Pose invocation (including effective weight)
before FireEvents. At Finish require one invocation, unchanged
generation/flags/rate/position scale/length, full raw blend,
previous time equal to start time, forward nonwrapped key time
in bounds and exact equality with current queue. Revalidate
again during CPU publication. Invalid stamps carry RunMutation
and zero generation; the existing order association refuses.
The runtime diagnostic adds run_generation.

The off-game fixture exercises the continuity predicate and
temporal refusal; it does not invoke native event callbacks.
Production instrumentation compiles in review builds only.
Other writers (e.g. native callbacks on unrelated objects,
visual scale, model memory changes and attachment writers)
are not fully attested. No per-overlay lifetime, GPU proof or
native path certificate. Live interval stays Unknown, all legacy
guards retained. No new native hooks or changes to animation.
