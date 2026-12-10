# RF-4F.8F — integrated direct-skin temporal observation

Baseline 71e8b0d5f90605bb75da8ce18f813ecd4ce223da. Move existing temporal instrumentation to contact
capture builds so the real scene suite can exercise StepObject (native
hook flags unchanged). Tag successful SkinObject solves during the final
Finish scope with root/scene/frame/thread/step/solve order/run generation.
Scope is restored even on exception. Only direct actor solves qualify;
graft and independent attachment producers are not assumed synchronized.

RenderSnapshot.Publish precedes the renderer's DbBonePublish.
Consequently a valid stage sample does not imply CPU upload publication.
Retain solve stamps for current and previous copied CPU palettes.
Join stable captured skin resource IDs across the outer capture, actual
skin influences, live recipe/range identity, actual solve and temporal
association. Distinguish StageSample and CpuPublishedSample; neither
authorizes motion. No rigid or attached inventory accepted by this
initial integration gate. Missing material/scene/dynamic proof persists.
CPU publication history is a call sequence, not a frame interval.

Real scene fixture: synthetic native input/walk, actual animation
step, actual skin solver, arena and recipe, CPU publication, stale
publication identity, actual arena free-list and recipe quarantine
reuse, and animation restart refusal. No live game, native movement
execution, GPU fence, continuous collision or numerical proof.
Existing interval remains Unknown and movement guards are unchanged.
The join is deliberately narrow; attachment and rigid geometry require
additional interval/producer evidence. Capture-build overhead increases.

## CI correction (run #68)

The standalone wcs-contact-check project links WorldCollision sources
by wildcard but excludes scene-dependent adapters. IntegratedSkinTemporal
references ActorPoseReference and the actual DB, so it belongs to the full
scene project, not the standalone math checker. Exclude this adapter from
the standalone compile; leave its actual scene fixture and all assertions
unchanged. The native review build still includes it.
