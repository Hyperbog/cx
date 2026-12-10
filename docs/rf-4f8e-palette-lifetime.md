# RF-4F.8E — palette allocation, solve and CPU publication evidence

Baseline 8d54d0c52452e4b76054b67ec506b3578714f6ea. DbAllocBone assigns a revision; mutable
stage and cell access invalidates producer identity and records a new
write revision. Successful SkinObject solve records the full mesh
part handle. Shared dangly cells do not establish whole-skin evidence.
DbFreeBone removes evidence; a recycled slot cannot inherit allocation
or publication identity. DbBonePublish records actual call serial,
current write and copied previous-write revision (fresh history seeds
from its own write). CPU upload-stage equality remains required for
Published. These are not frame intervals or GPU fences.

Skin influence readback and ActorPoseReference require the producer
identity, revalidate the palette and all matrices, and revalidate live
arena generation/refcount plus existing recipe generation. CaptureStable
compares palette evidence even for equal resulting envelopes.
Actual named/stitched solver tests publish through DbBonePublish.
The posed scene fixture additionally exercises real LIFO free/reallocation,
equal matrix values, unsolved refusal, fresh history, subsequent history,
and same-value solve between captures. Synthetic stage fixture explicitly
marks its producer; no native/GPU execution is tested.

Scope: game-thread observation, no new resource leases, no atomic
cross-thread guarantee. PreviousWrite identifies copied CPU history, not
elapsed animation time or independently verified previous GPU matrix
contents. Retained mutable aliases can bypass write acquisition; recipe
and arena generation counters keep their existing semantics, no actual
arena or recipe recycling fixture in this phase. A resource can change
after capture. No renderer behavior or movement changes, no native
authorization; live interval remains Unknown.
