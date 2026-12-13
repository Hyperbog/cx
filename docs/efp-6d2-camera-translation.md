# EFP-6D.2 — independent fixed-camera translation reference

Baseline c9e5405c7219a44aded4f4774f5b0ef9b91f0652, EFP-6D.1 source audit.
Keep EFP-5D gameplay protected. No camera, character or animation writes.

CameraTranslationReference uses the existing convex pyramid SAT over the
whole declared straight eye displacement, including near corners and
eye. No body inventory argument; world obstacle collection remains the
same. A character/equipment contact is separately reported by the
compound review, not a camera hit. This does not authorize ignoring
physical movement constraints or removing body protection.

Test requested delta; if impact, project onto contacted vertical wall
tangents for horizontal requests and test eight straight prefixes.
Choose the closest tested delta to the original, no longer or reversed
motion. Full 3D translation is supported for requested/prefix checks;
no slope following or vertical tangent policy. Initial overlap returns
no delta; no historical side inferred. Contact includes padded contact.
Every candidate re-queries the same observed revision and tests the
full swept hull. No endpoint-only or infinite-plane approximation.

Coordinate domain ±4096m, supported well-conditioned triangles,
declared skin 0–1m, additional 2mm reference numerical cushion.
Broadphase uses double axis support, extra query cushion and outward
float conversion. Existing SAT float axes are not a formally verified
rounding bound; 2mm is not a universal gameplay standoff. Work charged
per query, 32 per triangle SAT, per contact record and tangent; at most
32 contacted faces, 8 prefixes, one shared budget and caller scratch.
No wall-clock or allocation qualification. Unknown invalidates all
previous candidates; permanent inventory/material/dynamic gaps remain.
NativeUnattested and Incomplete are unconditional.

Tests cover thin crossing with clear endpoints, finite wall edge,
near-plane contact before eye, skin, slide, prefix, retreat, vertical
motion, corner, initial overlap, stale/incomplete/budget refusal.
Existing saved-root WOK fixture checks camera-clear/body-and-equipment
contact using synthetic eye facing away, not saved actual pose.
Scene test exercises real draw collector and independent camera/body
review; marked stale revision refuses. No game asset changes.
CI required. Next EFP-6D.3: declared rotation and projection paths;
actual native path, animated reach, residual motion and final view
authority still unestablished.
