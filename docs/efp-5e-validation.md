# EFP-5E — gameplay checkpoint and isolated cursor gate

EFP-5D packaging commit 9c2eb9208911f259947befac2834a9f839f45e79; runtime c69dd9e205e48f061dd3b3af5b7018b4e7fa7b01.
Candidate DLL SHA-256 d3a952ed8381dc2ff313bd6f8b71d829c5571303a76e5ef1ca41dd2a80a047d6.
User reports ordinary movement, head-on wall response, recovery, diagonal contact,
combat, jump, camera/transitions PASS; body and equipment clipping FAIL; variation
NOT TESTED. Some walls reject movement, most still clip. New report: death screen
cursor remains captured. Retain EFP-5D as working gameplay reference, not a finished
collision fix; local post-install hash and full cx.log still needed.

## Isolated change

MouseLookService previously gated action capture on the world camera, dialogue and
CX keyboard ownership, not Native.ModalPanelUp or local player death. Reuse existing
CGuiMan modal reader and verified CNWCCreatureStats.Damage (vanilla row 5 = dead,
not a guessed HP offset; custom rows and missing stats are unknown). Require layout
and live camera before resolving player stats. On the next SDL event during a stock
modal or observed death, reset cursor-key latch, end action capture/drag via existing
release routines, and forward original event without aim pinning or jump interception.
Do not reacquire while those gates are asserted. Suppress action-toggle chord then.
No new hook, raw memory offset, camera pose write, movement/geometry policy change,
resource change, or changes to the independent free-camera owner. Existing SDL thread
owns the release; no render-thread SDL call added. The release occurs on input, not
an asserted instantaneous event-free death callback. Native death panel modality,
server damage update timing and cursor visibility after release are not live verified.
If death panel is not modal and the damage byte is unavailable, behavior is unknown.
Off-game fixture checks modal/death/unknown policy, not the native event sequence.

## Next gate

CI must compile and execute the fixture before packaging. Preserve EFP-5D DLL and
rollback. Validate ordinary mouse look, native modal prompts, death/load/respawn/exit,
no cursor recapture while menu open, resumption of look on living gameplay. No extra
collision test build until existing EFP-5D log reviewed. Inspect per-input wall
coverage, chord_gaps, body_box_complete, body_box_impact, body_sphere_only and
native path/readback. Positive physical-wall and body-contact evidence plus current
native authority remain prerequisites to live mesh enforcement. Missing geometry
or bounding-volume overlap alone does not qualify. No new enforcement here.
