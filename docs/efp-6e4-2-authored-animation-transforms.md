# EFP-6E.4.2 — authored skeletal and animation data qualification

Baseline 5da96cffdb7b74345a3f778955f804e4de1194ed. Original xp2patch.zip reopened read-only. Python struct/NumPy/SciPy independent audit of known source assets; no game or Alloy execution (dotnet unavailable locally). Existing Alloy source reopened at exact baseline. No new production parser or behavior. This is an authored-data checkpoint, NOT runtime skin/attachment/continuous pose qualification.

## Inheritance and track census

| Model | SHA256 | Declared animations | Valid binary transform tracks/keys |
|---|---|---:|---:|
| pmh0 | 23fc893a8d18df461052ef978f33b7805da9188546833c0620b3a6014117d45a | 0 | ASCII rig |
| a_ba | a38c9f0de00a7e401419d1e668ad1b9d825cfc9635712cdb9ae63e840104ee2b | 165 | 6944/50217 |
| a_ba_non_combat | 6222498236772cb30d44d92ed4819842f9a0b17d95a0bbfe081d447c66a7f717 | 56 | 1039/7960 |
| a_ba_med_weap | 9894151ab16d5439e2fedc500c9b44c4e03cad664e8e4e7e6883e1072a82419d | 67 | 1354/11737 |
| a_ba_custom | c29d502d2b9fc830ba90302236fb2247d999dd6c851437e370fc21a936fd23c4 | 3 | ASCII names/hierarchy only |
| a_ba_casts | 911a1b316cae62adfe94782b0a3083730f1601a4e5c4802d48a57bf4436adfb4 | 19 | 421/2981 |

Actual supermodel chain in table order, terminal null, all animation scale 1.0. 310 declarations, 172 distinct case-insensitive names (first declaration along chain wins in ModelCache.Anim Own/FindAnimation; fallback only terminal default). Binary audit: wrapper sizes, array extents/counts, child offset uniqueness per tree, finite keys, controller format and value ranges checked for IDs 8/20/36. 9758 transform tracks, 72895 keys, 9495 orientation, 263 position, zero scale, zero Bezier, zero invalid layouts, duplicate/decreasing times or quaternion norm deviations >.001. Not every nontransform controller, event, or ASCII key decoded.

First attempt asserted equality of animation geometry header node count and reached tree; failed. Retry explicitly recorded mismatches, walked reachable nodes without treating header count as authority (consistent with MdlBinary.ReadAnim/ReadNode). 202/307 blocks differ: 162 a_ba header57, 23 non_combat header25, 17 casts header26. Walk header57/reached55; walk_swordr header57/reached36. Not established why header counts differ; no missing pointer fabricated. Binary hierarchy mapping onto pmh0 (56 nodes) pairs roots, then unique case-insensitive child names under mapped parent, independently reconstructing ModelCache.Anim.Bind/Match for these inputs: 11885 occurrences, 11271 matched, 614 unmatched, 196 transform tracks on unmatched nodes. Walk/run bind53/55; missing belt_g/belt_pelvis. walk_swordr binds36/36; this torso_g overlay is not a full locomotion animation. Do not infer a separate belt graft.

## Authored single-run sample measurements

Independent column-vector composition of base rest transforms then bound track values; full weight, scale1, endpoint-clamped linear position and SciPy normalized shortest-arc quaternion interpolation, parent-before-child. 121 uniform samples including endpoints per named clip, 10 clips, 1210 samples. Not engine float/curve parity, not executed transition/layer/IK or actual meshes, not continuous maxima. Values below model-local Y of foot/hand anchors, not signed world clearance. Sword endpoint proxy uses point (0,.93144,0) transformed by rhand, without asserting actual attach offset, scale, visibility or component composition. It is an illustration of directional variation, not a true sword tip.

| Clip | Length s | Left foot Y min/max m | Right foot Y min/max m | Right hand Y min/max m | Proxy max XY radius m |
|---|---:|---|---|---|---:|
| walk | 1 | -.51678/.26549 | -.51643/.26604 | -.16130/.23868 | 1.01233 |
| run | .8 | -.55438/.45644 | -.55336/.45649 | .05996/.42263 | .96298 |
| pause1 | 2 | .10322/.10323 | -.22727/-.22710 | -.06723/-.01138 | .99263 |
| pause2 | 2 | .10318/.10324 | -.22781/-.22710 | .03646/.09266 | 1.03297 |
| cwalkf | .5 | .09156/.32648 | -.41633/-.14818 | .16492/.28133 | .75725 |
| cwalkb | .5 | .09178/.32648 | -.41633/-.14817 | .19196/.38231 | .78468 |
| 2wslashl | 1 | .32530/.51270 | -.44089/-.31316 | -.45724/1.34446 | 2.18678 |
| 2wslashr | 1 | .31957/.32648 | -.41741/-.17880 | -.29561/.85268 | 1.81653 |
| cturnr | .5 | .31814/.34669 | -.41908/-.38087 | .26012/.26804 | .63821 |
| walk_swordr | 1 | -.07570/-.07570 | -.07570/-.07570 | .05996/.17024 | .99226 |

Rest foot anchor Y approximately -.07570. Walk and run excursions already invalidate using authored rest bounds as a full locomotion envelope. Combat proxy and root-relative hand samples cannot define a locomotion radius. No exact saved active animation known.

## Skin/graft/attachment dependencies

Fresh cloak ASCII audit: 212 weight rows, 436 positive influences, at most 3 per vertex, all 16 named weighted bones exist in cloak and pmh0 trees. Cloak mesh local position (0,0,1.25); no explicit bind fields. Own authored bone rest vs base same-name bone rest: maximum translation difference .00295841m, orientation difference .000018705 degrees. Independent derived own-rest bind check (column-vector meshRest inverse * boneRest * boneRest inverse * meshRest applied per influence) yields maximum vertex discrepancy 4.38908e-7 m, consistent with weight-sum rounding. Algebraic sanity check only; no proof of runtime palette, stitched influences or actual graft. Chest/head dangly still unqualified. Skeleton has head under head_g, rhand under rhand_g, lhand under lhand_g, cloak_g under torso_g. Named hand nodes are candidate anchors, not attested live equipment placement.

Reopened actual Alloy:
- MdlBinary ReadAnim/ReadControllers preserves parent tree and position/orientation/scale; ModelCache.Anim Bind/BindUnder uses parent hierarchy and partial matches. DbAnim.Pose PoseTree/Control applies position scale, blend weight, optional KeyCurveService position/turn interpolation, graft composition and alternate model. SampleFloat/Vector/Quat and AnimKeys.Slerp are authoritative implementations, not SciPy. Curves, blends and other layers must be explicitly included or refused.
- DbAnim.SkinNames NamedBind derives row-vector bind = meshRest * inverse(boneRest), NamedPalette = bind * boneWorld * inverse(meshWorld); caches by identity, resolves names across attached root. DbAnim.Weave can change influences, slot binds and names. DbAnim.Skin also uses binary bind records. Source-derived matrix formula agrees with independent rest sanity check, not actual palette parity.
- DbXform.Attach SnapAttached uses parent PartWorld, orientation mode, offsets and actual attachment state; DbAnim.AttachmentProvenance rejects opaque scaling, graft and nonstandard modes as range candidates. DbAnim.ExecutedRigidRange and ExecutedSkinRange already require scoped run, hierarchy, owner/range generation and palette evidence. Reuse these and AnimationTrackRange rather than parallel production implementation.

## EFP-6E.4.3 handoff

Static track/hierarchy and authored transform feasibility reviewed; source-data checkpoint closed with explicit gaps. Next implement a bounded conservative offline continuous envelope using actual binary tracks and existing AnimationTrackRange/PosedIntervalReference/DbAnim.UnifiedEnvelope contracts, starting with walk/run and rigid feet; distinguish root translation and per-part support, rotations and blends, preserve outward rounding and refuse unbounded/unknown tracks. Add an executable reference fixture using legally supplied local assets (no licensed MDL committed), compare dense samples as a falsification check, not as proof of enclosure. Expand only after bound evidence to named skin, grafts, weapon placement, dangly, optional curves/turn/idle/combat and all pose changes. No blanket fixed radius, native/renderer authority or runtime guard. Live parity, actual asset precedence, animation composition, continuous skin/dangly/equipment and native movement integration remain unqualified. No gameplay test, package, source behavior or assets changed. EFP-5B/EFP-5D and hard blockers retained.
