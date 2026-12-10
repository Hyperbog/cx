# RF-4F.8C — attachment revision and sampled compose provenance

Baseline 4c6933bfcf548b5fc5ce5873c75c09386c273898. Capture builds track global and per-slot
attachment revisions; saturation permanently refuses. Instrument
SetAttachTo, SetAttachPart, changed RiderParent, direct reanchor,
object creation/retirement/tree rebuild, composed flags, base
scale setter, visual scale setter/ramp, visual transform install,
behavior setter and world-model behavior execution. Global
invalidations deliberately include unrelated changes. No extra
native calls, no changes to placement.

Record actual attached-object compose inputs (effective attach
factor, adjusted scale, frame, identity, matrix, opaque writer).
Read only same-frame samples with matching current identity and
owner revision. Follow nominal parent dependencies separately
from actual anchor chains. Opaque visual callbacks, ramps,
behavior, and graft scale are not continuous declarations.
Actor step and publication association refuse observed attachment
revision changes. Runtime diagnostic adds attachment revision
and observed/refused/opaque counts, not permissions.

Real DB fixture exercises actual same-value anchor, parent and
visual scale setter revisions. Pure fixture checks revision
equality, missing and saturated revisions. No positive live
compose/temporal qualification yet. Direct external memory
writes, uninstrumented writers, anchor reuse between observations,
callback provenance, global over-refusal, and actual renderer
execution remain gaps. No live attachment range is supplied.
Interval remains Unknown; all legacy safeguards retained.
