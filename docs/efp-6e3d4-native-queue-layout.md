# EFP-6E.3D.4 — native queue layout and reader feasibility

Baseline c49b1fac3af4c78d180da10f0cd0379376223264. Exact-SHA Windows run 118 (49164566126, job 151240965466) passed EFP_HOST_QUEUE_INVENTORY_PASS (104), EFP_HOST_ACTION_LIFETIME_PASS (144), EFP_NATIVE_RETIREMENT_LEDGER_PASS (262) in managed and NativeAOT (dynamic_code=False), WCS_FULL_SCENE_REVIEW_PASS and native compile. Reference qualified offline.

Reopened /mnt/data/nwmain.exe, SHA256 3b7cb1252e0edb2ce22d7971f333aade027039ae30a45b4bc64732c3e6bec73a; PE32+ AMD64, Windows 8193.37-17 exact previous image. Read-only objdump -p, -h and -d -M intel. No execution. RVAs/offsets below hex.

## Statically corroborated field map

| Object | Offset / size | Field | Instruction witnesses (RVA) |
|---|---|---|---|
| CNWSObject | 100 / 8 | pointer to internal action list (NOT inline header) | 48b80e ctor store, 48ce77 AddAction load, 4ac031 dispatch load |
| CNWSObject | 240 / 8 | active action pointer | 48bc1b ctor zero, 4ac08a assignment, 4ad009 clear |
| CExoLinkedListInternal | 0 / 8 | head | 48b802 ctor zero, 168ffe AddHead, 169089 AddTail test |
| CExoLinkedListInternal | 8 / 8 | tail | 48b7fe ctor zero, 169081 AddTail |
| CExoLinkedListInternal | 10 / 4 | count (uint) | 48b805 ctor zero, 169092 increment, 16928a decrement, exported Count 4ab6b3 |
| CExoLinkedListNode | 0 / 8 | previous wrapper | 16906d AddTail, 169243 Remove |
| CExoLinkedListNode | 8 / 8 | next wrapper | 168fec AddHead, 169246 Remove |
| CExoLinkedListNode | 10 / 8 | payload pointer | 169085 AddTail, 16924f Remove, 452cbe abort |
| CNWSObjectActionNode | 0 / 4 | action type (uint) | 48cc1c AddAction store, 4ac091 dispatch read, 452cc7 compare 33 |
| CNWSObjectActionNode | 98 / 2 | group | 48cc57 store; not command identity |
| CNWSObjectActionNode (drive) | 50 / 4 | sequence integer | existing verified 3b92ae read; not transport identity |
| CNWSObjectActionNode (drive) | 60 / 4 | remaining continuations | 452ccc abort zero; not retirement |

Header and wrapper are each separately allocated 0x18 bytes (48b7ec–48b80e and 169040); payload 0xa0 bytes (48cb98). Count is a DWORD, not pointer-sized. For a bounded reader reject counts >32 before conversion to int. Read payload type before interpreting drive-only fields. No raw pointer arithmetic in services. These are static field measurements, not live object validity.

Existing build TSV already has CExoLinkedListInternal.head and CExoLinkedListNode.next/data at 0/8/10, both OSes. Views.g.cs maps Node.Data to CNWCVisualEffectOnObject, inappropriate as an action payload. Need a separate typed raw/action view in framework, not a visual-effect cast. New owner queue/active, list tail/count, node prev, action type/group fields need measured Windows rows and generated views per ADR-0031. Do not add unresolved Windows-only fields to shared required classes in a way that disables existing Linux consumers; isolate feature-specific classes or gate. EngineLayout.Require checks build/offset presence; Probe tests limited field expectations via raw dereferences; InImage checks image range, not heap lifetime. None is a heap read-safety primitive.

## Additional lifetime / mutation evidence

Export AddAfter 168df0 (list this, payload, existing wrapper) links next/prev and updates tail/head/count; distinct writer not covered by existing reference Before. CExoLinkedListInternal destructor 168dc0 walks next and directly frees each 0x18 wrapper; it does not clear header fields. CNWSObject destructor 48bf10 pops queued payloads at 48c163, performs inline parameter cleanup and frees 0xa0 payload at 48c1fb; later invokes list destructor at 48c410 and frees list itself at 48c41e. Thus destruction can bypass ordinary supported writer/retirement edges; address and apparently matching header after destruction cannot attest lifetime. Queue ctor 48b6c0 separately allocates internal header; no stable list identity across object recreation. Unsupported AddAfter/owner/list teardown must invalidate; never dereference retired wrapper or payload.

Fresh SHA256 fingerprints of measured spans (RVA/length):
- 48b6c0/41 48bc340fae842b5e7a979791cbaa869951dba5472db0af036ac49db922748fa0
- 168dc0/2c c77bceca412c56826cbaa3df3b549bb0f0ae80c97ef81083ea57cd079242a307
- 168df0/d6 9483b47d54d2f896a1d823fd06dd941d234ab3911670c48c87e7e40fae91f4f9
- 4ab6b0/7 47e42ccc8a8579cf780b1b10a6c3b1faea119c148b023f7c7a6d3fbec1e3a261
- 48b7ec/29 a4d7decb4e72f5be1f26f975207b4cf96ba0e5a13a8fd662b40443eded4e1b2a
- 48c14a/e0 f7b73ac6d4274b6bc2abfa56297705551f5ceae578aa56e5e3b99957821d5c65

## Reader feasibility decision

Proceed with a framework-owned bounded read-only diagnostic reader, not a live retirement adapter. First implement measured layout declarations and a fallible copy/traversal core with injected memory source, checked ranges, count cap, null/alias/cycle checks, exact forward/backward chain, separate active sample and repeated header/owner/mutation fence. Refuse mixed/non-drive, unrecognized generations, unsupported or changed scope. Page-readable checks, repeated snapshots, try/catch and native pointer equality cannot establish live object lifetime or exclude ABA; a future native memory source needs independently scoped live host ownership, same-thread writer coverage and a safe copy mechanism. No arbitrary heap traversal, foreign thread read or raw retained pointers in published records. Existing scoped OnAiDrive is a possible diagnostic entry while a validated active object is live; cannot initialize the empty-queue ledger at an executing action. Capture must be cold/default-off and never feed seals or movement decisions. Initial inventory needs a separate safe pre-dispatch boundary; do not infer generations from address or recover missing mutations. Static offsets feasible; live ownership remains unqualified. No runtime reader/hook or layout registration in this documentation checkpoint. No changes to EFP-5B, EFP-5D, legacy movement or package.
