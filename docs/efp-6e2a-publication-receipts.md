# EFP-6E.2A — ordered frame publication and CPU pass receipts

Baseline 57f004b02f8958869d4ffaad303891229c023b0c. EFP-5D protected. Diagnostic CX_CONTACT_CAPTURE path only; no enforcement.

Actual production paths: RenderSnapshot.RequestView builds ordered records; Publish folds fog (may rebuild projection), invokes the fold delegate and retires dirty sets before publication. SeamDraw.Boundary calls Publish, CloseViews, DrawViews, GUI and Release. DrawViews iterates every record, PerViewWithState latches snapshot matrices, DrawView calls the world Pass or returns without it. The alternate PerView uses Drain; Take/Release is also exercised by the threaded scene self-check.

This checkpoint records a bounded value snapshot for every ordered view after fold and at publication, associates the publisher thread and lifecycle epoch with frame index, then records ordered CPU pass returns at the actual DrawViews loop. A skipped or overflowed request (including GUI, conservatively), absent fold, changed record, missing world pass, incomplete loop, GUI failure, unsupported Drain/Take or stale lifetime cannot produce a positive ordered-return receipt. Stop/Resume invalidate the latest receipt. Two fixed arrays are allocated with the two frame objects; per-view lock overhead and populated workload cost are unqualified. No gameplay condition consumes the receipt.

A positive receipt means the ordered world delegate returned, NOT that the delegate submitted work, GPU executed, presentation succeeded, physical geometry was complete, camera intent matched or a continuous interval was safe. No authority is granted even by default. This is 6E.2A, not full 6E.2. Next audit actual Pass assignment/early exits and backend submission paths; bind camera intent/scene mutation provenance and renderer use. Threaded and alternate paths remain explicitly unsupported. No runtime package.

Scene self-check adds synthetic lifecycle/ordering/refusal checks and the real threaded publish/Take/Release check. CI pending.
