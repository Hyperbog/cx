# RF-4F.9E — declared swept envelope reference

Baseline 108d3c7a6e973fe05010730873c7b7b764d561e6. One common-origin sphere, explicit caller-declared
linear root path and independently declared continuous radius. Require
same scene/session key, nonzero actor/rig/pose, numeric sample availability
and sample radius <= clip radius <= declared continuous radius.
These comparisons are sanity gates, NOT evidence of continuous
containment. The declaration must enclose actual geometry at all times
for the mathematical reference to be useful. No live producer exists.

Reuse spatial-store broadphase, outward-rounded region bounds and
CameraSphere.Sweep. Preserve initial and new potential impact flags
separately (first new impact fraction, infinity if none). No escape
authorization, no body/equipment attribution from one sphere. Reject
self candidate, duplicate/missing actor owner, stale revision, incomplete
or malformed inventory, coverage, scratch and aggregate budget failures.
Scene adapter owner-thread/revision and marked mutation guard.
Caller provides complete owner set; no proof of native ownership.

Managed and AOT pure fixture: 240 exhaustive comparisons using same
narrowphase kernel (not independent geometric oracle), sparse work
and zero warmed query allocation checks, descriptive latency. Actual
mixed skin/rigid scene envelope with synthetic route and triangle;
separate actual DB world scan adapter with explicit fixture radius
and route, stale and missing draw refusal. No timing threshold and
no live end-to-end performance claim. Native runtime logs NotDeclared
and retains interval Unknown. No live root path, complete numerical
interval, GPU, prior pose, graft/nested attachment or full world
coverage established. No movement change, package or install.

## Run #75 corrective benchmark qualification

The managed standalone fixture reached its allocation assertion after
all 240 exhaustive comparisons and preceding refusal checks; 176 bytes
were observed across the 128-query measured loop. The original warm-up
called Run alone, whereas measurement introduced generated record equality
and timing. Lazy generic comparer initialization is a plausible source,
not established by the log. Warm the exact timed/validated path, compare
all six result fields explicitly, retain the zero-byte whole-loop assertion,
and add first allocating iteration and maximum per-iteration allocation
diagnostics. All original geometry and budget assertions remain. No
production code or acceptance condition changes. Pending corrective CI.
