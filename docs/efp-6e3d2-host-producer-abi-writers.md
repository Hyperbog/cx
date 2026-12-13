# EFP-6E.3D.2 — host producer ABI and alternative writer audit

Baseline 950f84935e496d5837abfb4cb519a3c0bac2bcc6; exact-SHA Windows run 117 (49160567369, job 151228219888) succeeded: EFP_HOST_ACTION_LIFETIME_PASS 144 assertions and EFP_NATIVE_RETIREMENT_LEDGER_PASS 262 assertions in managed and NativeAOT (dynamic_code=False), full scene review, native compile. Offline only.

Fresh read-only inspection of mounted nwmain.exe, SHA256 3b7cb1252e0edb2ce22d7971f333aade027039ae30a45b4bc64732c3e6bec73a, PE32+ AMD64. GNU objdump -p/-d -M intel, PE section mapping and .pdata records. No execution or modification. All RVAs are hex, image-specific. ABI observations below are static candidate contracts, not runtime detour qualification.

## Export and argument boundary

| Entry RVA | Windows x64 observed/export contract |
|---|---|
| 168ed0 AddBefore | pointer(list this, payload pointer, existing wrapper pointer) |
| 168fb0 AddHead / 169030 AddTail | wrapper pointer(list this, payload pointer) |
| 1691f0 Remove | payload pointer(list this, wrapper pointer) |
| 1692a0 RemoveHead / 169330 RemoveTail | payload pointer(list this) |
| 48cb80 AddAction / 48ced0 AddActionAfterFront / 48d3f0 AddActionToFront | void(owner this, uint type, ushort group, uint count, fixed typed parameter pairs); do not approximate the full stack ABI |
| 4ac010 RunActions | void(owner this, uint, uint, ulonglong) |
| 3870b0 creature ClearAction / 41e710 base ClearAction | int(owner this, payload pointer, int head flag) |
| 490b80 ClearAllActions / 491570 DeleteCurrentAIAction | void(owner this) |
| 490d20 ClearAllHostileActions / 498860 RemoveGroup | void(owner this, uint / ushort respectively) |
| 4963f0 LoadActionQueue | void(owner this, CResGFF pointer, CResStruct pointer) |
| 452ba0 AbortDriveControl | int(message this, player pointer) |

Exports and register usage corroborate list signatures: AddBefore uses RCX list, RDX payload, R8 existing wrapper; allocates wrapper, sets +10 payload, updates links and count, returns wrapper; null existing wrapper branch returns null. AddAction uses ECX for allocation after saving owner RCX, EDX type, R8W group, R9D count, stack parameter pairs; returns void, not an insertion receipt. Base ClearAction is only six bytes (mov eax,1; ret): do not assume safe entry detour. No arbitrary interior detours.

## Additional concrete writers (fresh disassembly)

- AddActionAfterFront allocates a separate action at 48cef3 and can call AddTail at 48d242, AddBefore at 48d258, or AddHead at 48d26a. AddActionToFront allocates at 48d414, inserts at 48d6f1. New payload at head is not result-1 reinsertion. LoadActionQueue calls AddAction at 4968e8 with loaded type/group/parameters, not a received drive command. Unknown origin must refuse, even if wire matches.
- RemoveGroup 498860 iterates group at payload+98, virtual ClearAction at 4988fe; only return 1 removes wrapper (498910), then calls 48c880 with deleting flag 1 (498922). ClearAllHostileActions uses virtual clear at 490f71, Remove at 490f88, inline parameter cleanup and sized payload deallocation at 491018. Neither all-clear nor delete-current exhausts cancellation.
- **RunActions has additional queue pressure cleanup paths:** at 4ad18c pop head BEFORE virtual ClearAction at 4ad1a7. Success cleans/frees at 4ad1b6/4ad1c3; refusal reinserts the same payload at 4ad1d6 with new wrapper. At count above 1000 (4ad1eb), separate loop pops at 4ad203 and cleans/frees at 4ad213/4ad220 without the preceding clear decision. Do not map either pop to normal dispatch or require ordinary cancel-before-detach ordering for all paths. Reference cap 32 means these pressure paths are unsupported; invalidate, never pretend complete. Queue count is not coverage.
- Internal 48c470 (RCX payload) cleans typed parameters, does NOT free payload. Normal dispatch 4ad089 calls it then sized deallocation 4ad096. 48c880 (RCX payload, EDX flags) performs similar cleanup and frees payload only if bit 0 set; returns original address bits (not a live pointer after free). ClearAllActions and hostile clear inline cleanup, so hooking one helper misses writers. c10360 and c10370 are global jump thunks to c1148c, not action-specific destruction. No global allocator hook proposed.

Linear-disassembly exact direct call/jump target counts (whole decoded .text, not indirect or transitive call graph): AddBefore 14/5, AddHead 30/11, AddTail 57/32, Remove 49/19, RemoveHead 69/25, RemoveTail 2/2; AddAction 76/0, AddActionAfterFront 2/0, AddActionToFront 127/0, ClearAllActions 55/0, ClearAllHostileActions 4/0, DeleteCurrentAIAction 4/0, LoadActionQueue 1/0, RemoveGroup 2/0, RunActions 6/0. 48c470 has nine direct calls, including three inside RunActions. These counts demonstrate shared functions, not exhaustive writers.

## Fresh fingerprints (RVA/length SHA256)

- 168ed0/d6 d1f5357246976af9e810be3a866f1c71167586245dcfd4c6edd3894c9db77f6d
- 1691f0/ab 1831b99c0551d3245eb67c4946845d3512f98379f8512ac30916efa008d25fe5
- 169330/8d 9c67eb485d7bfe159007232dc45e19604193304f6a88994cd8130fdfd072784f
- 48c470/bb 95b9e6a9e50336aa0a6e66533f0fa2faa30c1e33fd8af2668a40f4edac698bd6
- 48c880/dd a4e08954620ddd76c2473897eb85f3c30914143fe1894647967d23b6cb070a7a
- 48cb80/34d 582bfeb74bb8b885aa9e6d66a781e2b228c0a56caf13337475187bbd68617f9a
- 48ced0/3e9 ec84569861362dd15a082eac4ea9984f364c4b8ede61dd8aecc0083ba7309c91
- 48d3f0/34d 37ab838d7f42944e2041a750831ecc6c1e71ef33cf8b64b568a29af56eb57e6f
- 490d20/338 a1e2fd01d13246d63ab8711345148bf44daba94f34c7ef9644964b76348fdbc0
- 491570/59 0d032c8eefb21b8e5f345fcb04920af704a988d7ab60c6337f2fca3cf44a4396
- 4963f0/5cc 4da8bad369780107aac5dc5f7fa3fde7f3b56e343acdc7d2649ed0e595c5eaa6 (entry unwind span only)
- 498860/f6 87cafdc6db03baf7b7cef2519e6b8718b207f11d7145c5aa130cd6c694a42c4c (five contiguous unwind spans)

## Next implementation boundary

Reference passed its declared supported subset, not these additional native paths. Start with scoped list observation and generation validation, not actual movement enforcement or positive destruction receipt. Need bounded initial/final full queue inventory (including non-drive nodes; unsupported refuse), queue owner and lifetime, active identity, mutation and reentrant/foreign writer invalidation; separate fresh head insertion from reinsertion and pressure cleanup. No absence/return-based deallocation inference. Unknown writer latches loss; preserve diagnostics across revocation. Existing HookService InstallAt has one owner and prepares before Commit; any partial preparation must forward untouched and publish no evidence. New native fields require EngineLayout/generated build views per ADR-0031, no raw arithmetic in services. No hook safety/actual runtime ABI validation, exhaustive indirect writers, full destruction or replication authority established. No binary committed. EFP-5B and EFP-5D protected. No package.
