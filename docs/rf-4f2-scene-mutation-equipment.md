# RF-4F.2 — scene mutation and attachment policy reference

Baseline 061cb951e857e233b09b592bf9c0390e1a01674a.
SceneDb.MarkClock persists across TakeDirty; dirty list length cannot
identify repeated marks. SceneSpatialReference owns its store on one
thread. Refresh performs two complete observed scene scans and inventory
audits, compares values and clocks, and publishes complete changed shards
(or a full recovery baseline). Query automatically retires marked stale
geometry before and after traversal, including frame and recipe changes.
No new native hook, native event producer or renderer dirty mutation.
This is cold reconciliation, not a per-frame optimized live index. It
does not catch unmarked mutations between Refresh and Query, missing
native objects, or ABA. All world coverage gaps remain. Partition rebuild
cost and cold scan allocation are still outstanding.

InventoryNative.Fill reads CNWCCreature.EquippedItems and maps box IDs;
InventoryModel.Slots distinguishes right/left hand, head, chest, boots,
arms, cloak etc. Neither establishes an item-to-render-part identity.
ActorAttachmentPolicy observes direct body, composed piece, independent
attachment, effect attachment, or unknown; full parent/anchor handles,
anchor name and rider link are checked, with bounded ancestry. An effect
class is not a physical passability proof; a composed piece may be armor.
No name heuristic assigns weapon/helmet/shield or cosmetic solidity.
CaptureStable compares this sampled provenance in addition to envelope
and skin identity. Existing ActorPartRole and contact decisions unchanged.
Native equipment identity, physical policy, automatic native mutation
events, continuous pose motion and dense performance remain unqualified.
