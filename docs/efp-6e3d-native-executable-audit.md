# EFP-6E.3D — fresh native executable retirement producer audit

Baseline 121b772c85acb6a1a9c0edfd37e2188bdad1158d; run 116 (49159058826, job 151223368216) passed 262 retirement and 21 drain assertions in managed and NativeAOT, full scene review and native compilation. Original user-uploaded nwmain.exe independently read and hashed: 21071872 bytes, SHA256 3b7cb1252e0edb2ce22d7971f333aade027039ae30a45b4bc64732c3e6bec73a; PE32+ AMD64, base 140000000, .text RVA 1000/file offset 400. Exact RF-4F.3 Windows 8193.37-17 image. GNU objdump Intel disassembly, exports and .pdata unwind records; no execution. Recomputed all sixteen common/motion-review Verified spans from EmbeddedDriveWindows.cs: exact matches. All addresses below are hex RVAs. No binary committed.

## Insertion and execution are separate lifetimes

Export CNWSObject::AddAction 48cb80 returns void; receives object/type/group and typed parameters. Allocates 0xa0 action object, populates parameters, and at 48ce81 calls CExoLinkedListInternal::AddTail 169030 with object+100 list and action pointer. AddTail allocates a separate 0x18 list wrapper, stores action payload at wrapper+10, updates list tail/head and count, returns wrapper. This is a useful scoped insertion producer; generic list functions are not drive-specific. Verify list identity, live payload/type and caller scope, not return alone. No raw pointer dereference after destruction. A wrapper and action require different lifetimes.

Export CNWSObject::RunActions 4ac010 (void, this,uint,uint,ulonglong). At 4ac062 RemoveHead 1692a0 detaches/frees only wrapper and returns action payload; 4ac08a sets object+240 active action. AIActionDrive at 4ace5c, common return 4ad007; 4ad009 clears active pointer BEFORE cleanup. Result 1 reinserts same payload via AddHead 168fb0 at 4ad05d (new wrapper, same action generation). Other results run virtual cleanup, destroy action parameters at 4ad089 and deallocate 0xa0 action at 4ad096. Neither pop, cleared active field, nor AI return proves retirement. Whole RunActions observation must account for repeated dispatch, nesting, cancellation, continuation and actual destruction, not one queue count or one return. Do not hook arbitrary interior instructions.

AI continuation at 3ba1a4 calls AddDriveAction with same group and wire sequence and decremented continuation count when step result=2 and saved count>1. It requires a distinct action generation even if allocator reuses a pointer. Constructor return alone is insufficient; scope insertion to actual executing parent.

## Cancellation and abort

ClearAllActions 490b80 gates object+ec, iterates queue, invokes virtual ClearAction (slot f0) at 490c27, removes only if result=1. Remove 1691f0 unlinks/frees wrapper and returns payload; parameter cleanup precedes payload free at 490cc9. A refused clear can leave queued work. Additional DeleteCurrentAIAction 491570 gates on same virtual return, pops wrapper, tailcalls 48c880 with deletion flag. Review all cancellation/free paths and reentrant writers before claiming exhaustive retirement.

Abort receiver 452ba0 resolves player, creature and QUEUE HEAD via object+100 list then wrapper+10; tests action type 33 and zeros payload+60 at 452ccc. It does not select the separate executing object+240 field. Returns 1 even with no matching head; malformed/missing player can return 0. Therefore abort may affect a different queued action than the currently executing action, and must not be inferred from receiver success. Parent may already have captured continuation count. Future ledger adapter must record actual affected generation or unknown, not blanket stop.

## Replication and correction

WriteGameObjUpdate_UpdateObject 4eb590 writes controlled path byte at 4ed266, may convert to zero via native override at 4ed258; stationary branch serializes zero count at 4ed28e even if path buffer exists. SendServerToPlayerGameObjUpdate 4d9140 finalizes message at 4d954c; nonempty successful buffer leads to send wrapper 4dc490 at 4d9577. Empty branch returns separate value. Serialization, buffer finalization, wrapper return, actual embedded transport enqueue and receiver application are distinct. Transport identity and all send branches remain unqualified.

Client function span 781e80–7857e8 contains zero-bypass/matched sequence gate and path clear via installer 783569, separate desired writes 783848/854 and correction initialization 78385d -> leaf 807670 (writes 512), separate root snap 783944. MoveCreatureToPosition 804840 has FIVE contiguous unwind spans through 804bec; timer clear 80487b before root setter 804889, decrement 80489b, early convergence clear 80490b. Observe full completed correction generation, not timer zero alone. New corrections or takeover invalidate prior association. No full client writer census yet.

## Fresh code-span fingerprints (RVA/length; SHA256)

| Span | SHA256 |
|---|---|
| AddTail 169030/73 | 42b95d7d06d1554539aa5e44df4ec057bb547ad2753494bbb9586578052fc635 |
| AddHead 168fb0/71 | c1efb4cc7193e301da993d33a8239d5c5687a72c846556e075b16b73017a9987 |
| RemoveHead 1692a0/8c | 2e0146785a58f4d9a7a7ff71a4e89fa05fd4aca5362450bda6d2005050e72741 |
| RunActions 4ac010/13b0 | c0cfc0570248fad53b768aa36864aec73ec8397413345b796c3a5ae5e50d2751 |
| ClearAllActions 490b80/196 | 1f0df6ca22287c0b700f947cfa4dc77c36831be67acdd1cff9b58069c0d503d5 |
| AbortDriveControl 452ba0/1a6 | 162b9992f9d37975d0fee9be007dd62c8c24ed7c2c29632faf45d51dab7bedab |
| MoveCreatureToPosition 804840/3ac | ccf9060927b3f32d32f8d68a7e97bd5db4a7058d02388945817e8964b0893e6d |

Fingerprints are measured spans, not authorization to hook. Next 6E.3D.1: complete scoped host action ownership adapter design (queue wrapper vs payload, executing node, successful clear, reinsert, final destruction), validate ABIs and alternative writers, and qualify pure producer-lifetime reference before runtime hooks. Replication transport and correction association separate later subphase. No live execution, full indirect-call census, hook safety or exhaustive retirement proof yet. All hard blockers, legacy operations, EFP-5B fence and EFP-5D protection remain. No package.
