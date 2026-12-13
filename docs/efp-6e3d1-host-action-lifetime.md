# EFP-6E.3D.1 — host action lifetime reference and adapter design

Baseline aaa9263e00c38dc2ece120223e9b772fbcf8c640. Uses the recorded exact-image EFP-6E.3D static audit, not a fresh disassembly or new native ABI validation. HostActionLifetimeReference is a cold serialized declaration model; 256 events, 32 retained action generations. An explicit initially empty all-drive queue is required. Unknown preexisting work, non-drive membership, unrelated nested insertions, unsupported concurrent mutation, wrong identity/order, and evidence loss must refuse. No actual native collection or native addresses: synthetic slot labels test reuse separately from monotonic generation. DeclaredEmpty is only empty within this model, not host seal, command delivery, or residual authority.

## Producer contract (design only)

| Native boundary from 6E.3D | Required evidence before mapping to reference |
|---|---|
| AddAction -> AddTail | Owner, exact queue identity, live type 0x33 payload, successful wrapper membership and fresh payload generation; bind receive or executing-parent lineage |
| RunActions -> RemoveHead | Exact former head and returned live payload; retire wrapper only; then separately observe active-field assignment |
| AIActionDrive | Same executing generation on entry/return; capture continuation insertion under exact parent; actual result |
| RunActions cleanup/reinsert | Active clear separately; new wrapper for same payload on result 1, or terminal parameter cleanup and completed payload deallocation; never dereference freed payload |
| ClearAllActions / DeleteCurrentAIAction | Actual virtual cancellation decision, exact detached wrapper/payload, completed cleanup and destruction; refusal preserves queue |
| AbortDriveControl | Actual selected queued head, type and continuation count write (or explicit no match); never infer from return 1 or active field |
| Controller/module/session lifetime | Revoke on changed identity, lost coverage, unsupported reentry or writer; preserve outstanding diagnostic hazards |

Generic list hooks are not drive-specific. Scope to verified owner/list and supported caller context, retain generation keys not live pointers in published records. Whole-function return alone cannot establish each internal transition; need safe supported seams and complete ordering. Do not install arbitrary interior detours. Prior code-span fingerprints do not qualify full ABI/alternative writers. Audit complete call graph, cancellation/free paths, ABI, safe entry hooks and actual runtime scope separately before implementation. Reference does not emit RetirementEvent or alter NativeRetirementLedger; adapter integration must not promote candidate lineage, queue removal or declared empty to authoritative retirement. No automatic continuation denial on abort; recorded head application is not proof of future count consumption.

Fixtures exercise pop/active/return/clear/cleanup/free, reinsert with reused wrapper slot, payload slot reuse, stale free, continuation and abort against a different queued node, refused and successful cancellation, missing cleanup and invalid order/scope/budget. Program invokes fixture for managed and NativeAOT. No behavior changes, native hooks, package or authority. EFP-5B fence, all legacy operations and EFP-5D protected. Next: CI and exact host producer ABI/alternate-writer audit.
