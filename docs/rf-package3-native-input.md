# Accelerated package 3 — native input intervention subset

Baseline 60210c320d0c2242f6b831125774948f0f6c3fcf. Package 2's final-pose chord is not authority for
movement. Keep all ActorRuntimeEligibility hard blockers; no render
geometry-based SetPosition, packet or animation override.

Replace the first-person M11 keyboard filter's "some tangent/prefix
exists" acceptance with exact native directional probes at both actual
and desired roots (within 2 cm). Interpret only 0 and 1; other returns,
invalid scope, server correction, airborne, or changed readback leave
input to native/legacy behavior. Full requested heading first, then
only requested diagonal axes, else zero native input. This may stop
earlier than the former preflight on a single-key oblique approach;
arbitrary tangent input is not synthesized. Retreat/tangent is
re-evaluated every input without a collision latch; not guaranteed
escape from native initial penetration. Preserve existing abort and
zero-step/native animation handoff, not forced idle or gait overrides.

Scope keyboard ownership to current actor/area IDs and pointers; allow
bounded stopped-path drain independent of last effective key state.
Guard the existing local waypoint write against changed prediction
readback and check both origins before accepting existing redirect.
No new native path write site. Native pointer equality is still not
a complete allocation lifetime guarantee. Recheck local ownership
and root after post-step probes before legacy rollback. Preserve
non-local guard, jump/combat/camera code, original trial preview and
all host ownership gates. No broad legacy replacement. Restore input
slots only while the same app/internal is current.

Off-game checks exercise exact selection, repeated block, native
clear retreat, diagonal tangent, corner, unknown and bounded drain.
Actual native layout/probe semantics and recovery require client
qualification. Continuous visual geometry enforcement remains
unqualified, and no guaranteed clipping fix is claimed.
