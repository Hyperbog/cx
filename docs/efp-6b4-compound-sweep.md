# EFP-6B.4 — integrated sampled compound and camera sweep

Baseline 48e663ac8339dc016410b84871ae77a7ca2ef836. EFP-5D remains protected.

Reuse existing finite triangle kernels: fixed camera pyramid translation
and constant-shape per-part AABB translation. Query one sampled draw
inventory per reference region, bind compound actor identity and reject
a mismatched root, stale revision, malformed world, own geometry or
exhausted budget. Report camera, direct, composed, independent, effect
and unknown candidate contacts separately. Missing boxes remain
incomplete, not clear. A no-candidate result retains permanent gaps.

Pass the current validated render envelope to the bounded coordinated
observer. Point review uses the same observed point-world revision as
the actor sample, with expanded coverage. An ordered observed chord may
also receive a separate region and revision; preserve the older chord
review. Both use final-pose shapes, translated counterfactually, not a
continuous native animation prediction. The camera reverse sweep tests
the same set of times; endpoint overlap is explicitly final. The
1 cm margin is query padding only, not a movement or physical margin.

Reference fixture uses the EFP-6B.3A saved root and three supplied WOK
face coordinates (IDs 37/38/57), rounded to floats. Body and camera
shapes are intentionally synthetic; the save does not contain live
pose/projection. Test stationary hits, translation, between-endpoint
contact, absent candidate contact, partial geometry, stale revision and
budget. No claim that these reproduce the actual clipped limb or weapon.

Two extra reviews capped at 65,536 work units each and one additional
cold scene refresh per eligible chord. Existing eight-attempt throttle
remains. Actual rotational/animated trajectory, live materials,
equipment completeness, direct scene producer fixtures and runtime cost
remain unqualified. No new enforcement, hooks, animation, camera or
native input changes. All hard blockers remain.
