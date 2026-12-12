# EFP-6B.5 — production foundation audit and integration gate

Audited baseline cc2b5b3a6c1edefb4c1f7cc1345c3cd836d11d9c. Protected gameplay EFP-5D.
EFP-6B.1–4 CI runs 49020670109, 49024895455, 49025884998,
49026997042 succeeded. Latest compound fixture has 11 assertions, not 10.

## Scope
The earlier reference fixtures and general scene checks did not directly
exercise the new primary-tile walkmesh and compound producer together.
Add a synthetic scene in the actual DB with a primary AABB tile, real
rigid recipe and arena, wall, observed actor box and camera envelope.
Check the joint scene query, material-ID mutation without a mark, fresh
recapture and marked invalidation. Extend the existing skin scene
fixture to call the actual compound reader using the effective palette.
These are not native gameplay tests or captured live poses.
The physical summary accessor also refuses marked stale observations.

The EFP-6B.3A JSON root and three WOK triangles agree with the fixture
coordinates (float rounding). Synthetic probes are not measured live
penetration. Physical summary is not an obstacle index or a permit.
The existing integrated sweep queries draw candidates, not WOK faces.

## Readiness gate
All seven ActorRuntimeEligibility.HardBlockers remain mandatory:
- NativeUnattested: pre-send intent ownership is not host/path retirement.
- InventoryUnattested: actual active WOK, doors, overrides and coverage.
- MutationUnattested: unobserved writers/ABA and thread ownership.
- PoseUnattested: complete real blended/rotating/dangly trajectory.
- EquipmentPolicyUnattested: actual slot and deformation coverage.
- EscapeUnattested: bounded residual motion and safe recovery.
- LegacyConflict: one coordinated replacement, not stacked corrections.

The camera separately retains NativeUnattested. NoCandidateContact
is not authorization. Existing point/chord observations are cold,
bounded and potentially incomplete; not a per-input hot path.
Actual live performance has not been measured. No new hooks or
changes to native writes, camera placement, models or animations.

CI must execute both new producer markers before this phase is
accepted. EFP-6C may develop ownership/retirement contracts and
reference tests; runtime activation is blocked until all premises
are supported. Preserve EFP-5D and separate cursor-release validation.

## First qualification failure and correction

Run 49028381642 failed at actual skin compound numeric producer, before
the combined scene check. Source audit found that MeshArena.NewRange
uses generation zero for a fresh range, incrementing on slot reuse.
ActorCompoundSample.Create incorrectly rejected RangeGeneration <= 0.
Accept zero for a valid numeric box, still reject negative generations,
retain all producer-side recipe/range/palette identity checks and
HostRangeMatches. The engine-free fixture now covers generation zero,
changed generation and negative refusal. Improve failed skin fixture
diagnostics without relaxing its positive geometry requirements.
This is a source-confirmed validation mismatch; a new CI run must
confirm whether it explains the failed fixture and whether the rest
of the integrated scene checks pass.
