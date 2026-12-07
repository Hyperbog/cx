# RF-4F.2 — narrowphase and partition costs

Baseline 905729f88ad909df435d1d692ac287b20374d479.
Previous NativeAOT actor P95: 0.0232 / 1.7550 / 8.6563 ms;
partition max allocations 31152 / 31152 / 131264 B.

Actor review only needs InitialContact / Impact / Clear / Invalid, not
the earliest fraction. Classify uses the same SweepCore predicates and
input, initial and endpoint checks, returning as soon as an impact is
known (after the face phase or an edge/vertex phase). Full Sweep retains
earliest fraction behavior. No contact is skipped because another
actor part hit, and ownership, invalidity and budget checks remain.
Both paths share the kernel; differential classification checks are
not an independent physical oracle. Existing exhaustive fixtures stay.

A median split tree with leaves of <=8 needs at most
2 * nextPowerOfTwo(ceil(entries/8)) - 1 nodes for nonempty input.
Replace the 2*entries array with that bound. Sort the owned entries by
full identity and reject adjacent duplicates, then construct the same
spatial tree. This trades an extra sort for removal of a per-entry
HashSet. No pooling, retained mutable buffers or reuse across revisions.
Apply checks aggregate count before building any changed shard.
Allocation and latency must be measured; the added sort may cost time.

A mixed 4096-case kernel benchmark alternates full/classify order on the
same runner, 24 batches each, records distributions and allocations.
Existing actor and partition benchmarks use the same workloads as before.
Those actor fixtures have many repeated coplanar faces; don't generalize
their speed to complex native areas. No new native hook or write,
no trajectory attestation, no movement authorization. Actual capture,
mutation discovery, physical equipment policy and native command
ownership are still unresolved. Reassess after CI; no claim of passing
the 1 ms / 64 KiB targets before measurements.
