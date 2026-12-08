# RF-4F.3 — observed native path lifetime and wire sequence

Baseline fad88d950182f045bcf8ddda34bec845e30ad594.
Reverified uploaded executable SHA256 3b7cb1252e0edb2ce22d7971f333aade027039ae30a45b4bc64732c3e6bec73a
and exact three code spans from audit part 2. Win64 installer takes
(creature, ushort count, Vector* points), no return consumed at 7fea93.
Advance returns int. DriveControl takes (message, Vector*, uint area,
ushort heading, byte sequence, byte flags); 6f26ee call discards return.
Only motion-review build, exact image/version and bytes, existing hook
service. All three optional hooks must prepare before observations enable;
partial preparation forwards native untouched.

On each watched installer entry retire old observed generation, including
same-count copies. Fresh serial publishes only on matching completion,
local player/area revalidation, nonzero count, matching count and cursor
at base. No dereference of waypoint buffer or caller points, no native
writes. Clear/failure/identity change retires. Watched actor is local
thread's most recent active keyboard scope; release/grace/identity change
revokes. Advance logs sampled generation and native result, not a path
commit receipt. Unknown native direct writes, missed threads, pointer/ID
reuse and unobserved session changes still prevent lifetime attestation.

DriveControl logs exact sequence argument BEFORE original; native packet
construction may fail, so call is an attempt, not send or acknowledgment.
Latest active attempt published for host observation; existing matched
actor/area scope and exact action+50 byte, age <250ms. Zero is valid,
nonconsecutive values allowed, no modulo inference. Matching latest
attempt is only a candidate: duplicates, wrap, delayed actions, send
failure, continuations and concurrent revocation not proven resolved.
No packet-handler hook or action serialization attestation yet.
New rows share 1024 native-order log budget. No behavioral change.

Next gate: trace AddAction serialization and receive/controller lifetime,
ordinary host refusal and separate recovery; establish complete native
mutation/command evidence before replacing legacy M11 gates. No gameplay
test required at this checkpoint. No authority or production change.

## CI correction
Run 47987586986 passed 21 lifetime assertions in JIT and NativeAOT, but
native DLL compilation rejected direct action+0x50 arithmetic (CX0001,
ADR 0031). Register the measured Windows-only offset in EngineLayout and
8193.37-17.tsv, update generated view, and require its layout before
optional hooks prepare. CNWSDriveAction is a descriptive view name for
the scoped argument. No analyzer suppression or new native behavior.
