# RF-4F.3 — host delivery, action serialization and controller ownership

Baseline 3ac2d81e28c2837c468b499dfde21b02e6e1e3a7. Read-only GNU objdump,
export table and direct-call scan of uploaded nwmain.exe (21071872 B),
SHA256 3b7cb1252e0edb2ce22d7971f333aade027039ae30a45b4bc64732c3e6bec73a.
Reverified exact ZIP member; no execution. RVAs Windows 8193.37-17 only.

## Native receive and action data
Export HandlePlayerToServerInputDriveControl 452ec0: ReadFLOAT twice,
area/object ID, 12-bit heading, byte sequence at 452ffa, flags at
45300c. Overflow/underflow gates 45301b/302b, GetGameObject 45303b,
creature conversion, state and area checks at 453073–30a8. Before
453119 it may change combat mode, clear special attacks, ClearAllActions
490b80 and ActionManager(8). AddDriveAction receives actor, group ffff,
Vector ref (XY, Z=0), heading, sequence, flags, count=2. Handler ignores
AddDriveAction return, returns edi (can remain 1 without enqueue).
Do not intercept here and return fake success; effects precede enqueue.

AddDriveAction export 37e880 signature int( creature, ushort, Vector
const&, int, int, int, int). 37e8bf can mask flags with fffd for native
state. 37e9aa AddAction: type 0x33, group, typed pairs.
AddAction 48cb80 allocates 0xa0 bytes, initializes node, sets type at
48cc1c, group at +98. For ffff it allocates 16-bit group from object
+18 (skips ffff), fffe uses previous group +1a. These are NOT wire seq.
Parameter copier 48d2c0 records type at +4+4*i and copies sign-extended
32-bit type1/2 into +38+8*i (48d307), type6 byte zero-extended
(48d32a). Mapping for drive:
index 0 X bits(type2) +38; 1 Y bits(type2) +40; 2 heading(type1) +48;
3 sequence(type1) +50; 4 flags(type1) +58; 5 remaining count(type1)
+60; 6 initial byte(type6) +68. 48ce81 inserts node into action list.
AIActionDrive reads these fields; 3b9f97 copies sequence to path+20.
Direct-call scan finds receiver 453119 and continuation 3ba1a4 as the
two matching direct AddDriveAction call sites, not proof no indirect calls.
A continuation retains the sequence but is a different action node.

## Controller and replication lifetime
CNWSPlayer::GetGameObject 4ba840 resolves player+54 through server object
lookup, checks object type. FindClientByObjectId 55f720 scans player
array +100d8/count +100e0, matches +54 and resolved live object ID +8;
sentinel 7f000000 rejected. SetGameObject 4be5d0 writes player+54 at
4be65a or sentinel at 4be84f. Changed actor invalidates player update
state and can destroy a cached record (+a8). Direct callers include
possess/unpossess, character loading, module initiation and unload.
Same ID or pointer does not establish controller lifetime.

4ba950 is GetLastUpdateObject, not a controller-record getter. It scans
player's LUO array by object ID at record+7c. Constructor 4c19d0 zeros
+b4, CreateNewLastUpdateObject 4cbbd6 sets +7c. TerminateClientSidePath
3da85a writes (sequence-1) mod256 to LUO+b4, clears cached path fields.
ComputeUpdateRequired 4cb283 compares LUO+b4 with drive path+20,
sets update bits 0x7 on mismatch. UpdateLastUpdateObject 4e5dc7 copies
path sequence to LUO+b4. This is replication cache, NOT an ack.
WriteGameObjUpdate_UpdateObject 4ed227–266 serializes low path sequence
for controlled object; nonzero may become zero at 4ed258 when +8f8==1,
which is cleared. Client update branches at 78354d and 7837b3 compare
+2d3 only when driving and received byte nonzero; zero bypasses check.
783569 can clear path via installer; 8001f0 server path helper also
uses zero bypass (800243–25a) before validating path. Therefore sequence
zero is both a legitimate outgoing rollover and a native incoming
override/bypass. No sequence-only acknowledgment or custom retirement.

## Implemented observation
Motion-review-only hooks on exact verified receiver (452ec0/2e6),
AddDriveAction (37e880/149), SetGameObject (4be5d0/2cc). Existing hook
service, no new offsets, unchanged native arguments and returns.
Receiver scope validates current embedded player/area/lookup and
observed controller epoch, restores prior scope on exit. Action calls
on same actor and epoch record native constructor arguments/result,
not node identity or actual enqueue/readback. Nested continuations
outside receiver are not mislabeled as received. Wire association
remains candidate and requires exact byte/flags/actor/area, fresh lease
and epoch. Setter brackets a conservative GLOBAL epoch change, clears
wire candidate before and after, including same-ID and unrelated calls.
No claim of full controller/session lifetime coverage, cross-thread
atomicity, packet delivery acknowledgment, node lifetime or route
commit. The client zero-bypass helper is a reference for these specific
branches, not a generic packet acceptance policy. Off-game fixture
exhausts 256 current sequence values; no live hook execution yet.
Next gate: verify native refusal and recovery paths, in particular
replication of native refusal and client cleanup, then choose one
coordinated intervention. No new movement or animation authority.
