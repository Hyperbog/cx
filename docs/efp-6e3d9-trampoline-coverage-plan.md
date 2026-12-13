# EFP-6E.3D.9 — controlled trampoline and finite native lifetime coverage plan

Baseline ad5747ff366afd9bb9207f3607ad4ae687654c54; exact SHA run 122 (49170432272, job 151259722148) passed 18 overlap, 63 scoped copy, 16 copy, 104 inventory, 144 lifetime and 262 ledger assertions in managed and NativeAOT, real scene review/native compile. Offline qualification only.

Controlled test uses repository-pinned funchook 88388db3c69e16c1560fee65c6857d75f5ce6fd5 and native/funchook-win-rel32.patch through the existing Windows build. Read pinned public header for API; reuse the built funchook.lib and distorm.lib (static /MT). Separate MSVC process, synthetic MASM entry with the recorded AddTail 10-byte prologue, exact byte check before preparation; no game code, process injection or executable dependency. Verify prepare without install, distinct trampoline, actual patch, original arguments and exactly one original call, returned wrapper and linked side effects, second owner and null result, direct trampoline, uninstall/restoration and destroy. CI step after native compile, nonzero failure aborts workflow. Pending execution; does not test managed UnmanagedCallersOnly crossing, game unwind/exception behavior, original image relocation, downward allocator fallback stress, concurrent installation or actual game hook. No live detour expansion.

## Finite coverage gates (all required before persistent native ownership)

| Gate | Required proof | Refuse if unavailable |
|---|---|---|
| G1 Hook execution | Controlled native pass; separate NativeAOT callback/trampoline test, actual prepared/installed hook and exact game ABI in a diagnostic run | No live tracking |
| G2 Owner/list lifetime | Owner creation/teardown (48b6c0/48bf10), list destructor 168dc0, controller/module changes, no stale generation across address reuse; exact initial inventory | Invalidate whole scope before teardown |
| G3 Membership | AddBefore/After/Head/Tail and Remove/Head/Tail; distinguish new payload vs reinsert, all alternative writers including saved queue and group/hostile clear | Unknown or uninstrumented mutation latches loss; no sampled-count inference |
| G4 Dispatch | RunActions entry/exit, actual pop, active assignment/clear, AIActionDrive result and continuation lineage, result-1 reinsert; pressure cleanup separately refused | Missing or ambiguous intermediate transition invalidates |
| G5 Destruction | Exact cancellation decision, wrapper free vs action free, full cleanup including inline deallocations, 48c470 vs 48c880 and owner teardown | No deallocation from absence, AI return or cleanup return |
| G6 Ownership closure | Serialized mutation inventory, generation/transport origin, bounded scope, foreign/nested writer and missing event invalidation; cross-check independent lifetime/ledger models | No host seal |

Static audit records D.2 and D.4 provide candidate boundaries, not exhaustive indirect-call coverage. Do not hook arbitrary interior instructions or unrestricted global allocators. If no supported stable seam can establish G4/G5, mark authoritative native retirement blocked and evaluate a different architecture; do not proliferate synthetic tests or infer authority. Client replication/application/correction remains separate after host gates. New controlled harness only; no production source, config or native hook change, no gameplay package publication. EFP-5B and EFP-5D protected.
