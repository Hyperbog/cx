# First-person history and rollback

Use the [current candidate record](testing.md) for testing. Older notes describe
their own checkpoints. Historical paths stay in place for script references,
links and reproducible source comparisons.

## Build lineage on main

| Checkpoint | Source | Purpose |
| --- | --- | --- |
| RC3 HF1 | [ae9e4ee](https://github.com/Hyperbog/cx/commit/ae9e4eee9f42947bac18841b6bbd48cce65247e2) | [Startup correction](../release-rc3-startup-hotfix.md) and earlier fallback |
| ARCH4 | [62a619a runtime](https://github.com/Hyperbog/cx/commit/62a619a146af340ea3e22d51b617b07216e6795c) · [18270b8 package](https://github.com/Hyperbog/cx/commit/18270b8b0ea44d980dc56e55dae56b2e4cb485a7) | [Gameplay comparison baseline](../release-arch4-validation.md) |
| ARCH5 | [ee70dba runtime](https://github.com/Hyperbog/cx/commit/ee70dba3be3df493181086bf2f2c40a46ea8ccf0) · [4d29841 package](https://github.com/Hyperbog/cx/commit/4d29841f19d3c484587643540ee84204aea1eb7d) | [Current diagnostic candidate](../release-arch5-validation.md) |

Keep each verified package, its backup record and the corresponding configuration.
The [ARCH5 installer](../../tools/wcs-arch5-candidate/WCS-Install.ps1) restores
the actual previous DLL from a source-specific backup. If ARCH5 replaced ARCH4,
rolling it back restores ARCH4. Keep HF1 separately. Compare the previous DLL with
the hashes in the [validation guide](../release-arch5-validation.md) before
authorizing a replacement. Never use an unknown installed hash as approval.

## Historical research by topic

| Question | Starting points |
| --- | --- |
| How did the camera and body work begin? | [Early camera handoff](../nwn-first-person-camera.md), [body recovery](../efp-5a-body-recovery.md), [5D qualification](../efp-5d-qualification.md) |
| What do the numerical fixtures establish? | [Compound sweep](../efp-6b4-compound-sweep.md), [directional slide](../efp-6e5-2-directional-slide.md), [offline regression](../efp-6e5-4f3-final-offline-regression.md) |
| Who owns a movement or camera update? | [Movement handoff](../efp-6c5-movement-handoff.md), [camera trajectory](../efp-6d6-integrated-camera-trajectory.md), [host lifetime](../efp-6e3d1-host-action-lifetime.md) |
| Why are interventions restricted? | [Ownership](../efp-6e1-production-ownership-contract.md), [independent implementation](../efp-6e6c-independent-implementation.md), [contact exchange](../release-rc3b2-contact-exchange.md) |
| What changed between release candidates? | [RC1](../release-rc1-validation.md), [RC2](../release-rc2-validation.md), [RC3](../release-rc3-validation.md), [active-action observations](../efp-active-action-observation.md) |

For the full file list run `git ls-files 'docs/efp-*' 'docs/release-*'`
from the repository root. Use the pinned commits above for historical packaging
logic. Old staging scripts can reject current source by design.
