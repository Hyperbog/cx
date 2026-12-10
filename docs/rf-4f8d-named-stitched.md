# RF-4F.8D — named and stitched skin readback qualification

Baseline 7191cf43f7b189730ce15ce275c9c09bfbfafc18. Existing StitchBody/StitchPiece fixtures
have actual coincident ring vertices, a moved body mid bone,
a compiled authored inverse bind, and an unpartnered named
piece. Reuse the actual Subject, Stitch, SkinObject and arena
paths in the WCS full scene review. No manually authored
palette matrices. Verify both effective stitched influences,
full body bone chain, preserved authored bind and graft-derived
rest bind. The lone part remains unstitched.

NamedBind records full mesh, owner, root, anchor, bone and
bone owner handles, tree generations, and direct owner/root
attachment revisions when the existing solver resolves the
cache. The observer refuses mismatches; rendering/cache
policy is unchanged. Stitched observations must name the
actual held private recipe and generation. Negative tests
cover root tree revision, substituted bone-handle evidence,
and same-value anchor setter; tree re-solve is positive.
The substituted handle is not a real allocator recycle test.

Limitations: direct owner/root revision invalidation may
over-refuse after scale or same-value attachment writes;
the existing renderer cache need not rebuild at that edge.
Intermediate graft rest dependencies, other composed sibling
owners, live renderer publication/lifetimes and temporal
association are not certified. No native execution,
GPU proof or interval authority. Live interval stays Unknown.

## Run #65 correction

Run 48445342357 failed the new stitched fixture's two assertions.
Weave.HealGroup selects the first vertex with the fullest influence
set, not a union or average of bones. For equal single-influence
vertices the body wins: one used body slot, two used graft slots
(the shared root and its unshared mid). Correct the oracle and add
a second actual stitch with a two-weight body representative.
Expected used slot counts are 2 (body) and 3 (graft, whose derived
mid remains distinct from the representative's stated mid).
Verify both shared weights and resolved bind identities. No
production code or refusal condition is relaxed.
