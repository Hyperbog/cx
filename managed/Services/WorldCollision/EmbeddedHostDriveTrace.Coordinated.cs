#if CX_CAMERA_MOTION_REVIEW
using System;
using System.Numerics;
using CX.Engine;
using CX.Framework;
using CX.Services.Camera;

namespace CX.Services.WorldCollision;

public sealed unsafe partial class EmbeddedHostDriveTrace
{
    [ThreadStatic] private static CoordinatedDriveReview _coordinated;
    [ThreadStatic] private static CoordinatedKey _coordKey;
    [ThreadStatic] private static NativePoseTemporalReview _temporal;
    private static int _coordRows;
    private const int CoordLimit=512;
    private static void CoordLog(string detail)
    {
        try
        {
            if(System.Threading.Interlocked.Increment(ref _coordRows)<=CoordLimit)
                _log?.Info($"[wcs-coordinated] tick={System.Diagnostics.Stopwatch.GetTimestamp()} thread={Environment.CurrentManagedThreadId} {detail}");
        }
        catch(Exception){/* Observation only. */}
    }
    private static void RevokeCoordinated(){RevokeDrain();_coordinated.Revoke();_coordKey=default;_temporal=default;
        _endpointPending=false;CX.Alloy.Db.DbAnim.ResetPoseEndpoints();}

    // Cold, bounded readback of the real composed actor and observed world.
    // Executed only from the existing validated render publication boundary.
    // No host access to SceneDb, no inferred native curve, no enforcement.
    [ThreadStatic] private static bool _geometryBusy;
    [ThreadStatic] private static bool _endpointPending;
    private static int _geometryAttempts;
    private static long _nextGeometry;
    private const int GeometryAttemptLimit=8;
    private static int _geometryContextReported;
    // Independent from the movement row budget. At most one terminal row
    // per reserved attempt, plus one missing-context row per process.
    private static void GeometryLog(string detail)
    {
        try { _log?.Info($"[wcs-coordinated] tick={System.Diagnostics.Stopwatch.GetTimestamp()} thread={Environment.CurrentManagedThreadId} {detail}"); }
        catch(Exception){/* Observation only. */}
    }
    private static int ReserveGeometryAttempt()
    {
        while(true)
        {
            int n=System.Threading.Volatile.Read(ref _geometryAttempts);
            if(n>=GeometryAttemptLimit)return 0;
            if(System.Threading.Interlocked.CompareExchange(ref _geometryAttempts,n+1,n)==n)return n+1;
        }
    }
    internal static void NoteCoordinatedGeometry(nint actor,nint area,CX.Alloy.Db.DbId scene,
        CX.Alloy.Db.DbId body,System.Numerics.Vector3 root,long frame,CameraEnvelope camera)
    {
        if(!DetailedGeometryReview.Boot||_geometryBusy||System.Threading.Volatile.Read(ref _geometryAttempts)>=GeometryAttemptLimit)return;
        long now=Environment.TickCount64;
        if(now<_nextGeometry)return;
        int capture=0;long input=0;
        string outcome="exception";
        try
        {
            if(!CurrentCoordinated(actor,area)||_coordinated.State.Input<=0)
            {
                if(System.Threading.Interlocked.Exchange(ref _geometryContextReported,1)==0)
                    GeometryLog($"event=actor_geometry_status status=no_local_input_context frame={frame} scene={scene.Value:x8} body={body.Value:x8}");
                return;
            }
            var key=_coordKey;input=_coordinated.State.Input;
            // The preceding publication can arm one future step of this
            // exact DB actor. Never fabricate its start at publication.
            if(!_endpointPending&&CX.Alloy.Db.DbAnim.ArmPoseEndpoints(scene,body))
            { _endpointPending=true;return; }
            _endpointPending=false;
            CX.Alloy.Db.DbAnim.DisarmPoseEndpoints();
            capture=ReserveGeometryAttempt();
            if(capture==0)return;
            _geometryBusy=true;_nextGeometry=now+500;
            var identity=new CoordinatedGeometryIdentity(capture,Environment.CurrentManagedThreadId,scene.Value,body.Value);
            var poseBefore=CX.Alloy.Db.DbAnim.ReadTemporalPose(body);
            long attachmentBefore=CX.Alloy.Db.DbAnim.AttachmentRevision;
            var before=CX.Alloy.Db.SceneDb.Objects.MarkClock;
            long started=System.Diagnostics.Stopwatch.GetTimestamp();
            long allocated=GC.GetAllocatedBytesForCurrentThread();
            var stamp=SceneMutationStamp.Read();
            var resourceBefore=new System.Collections.Generic.List<ActorPoseReference.SkinIdentity>();
            var parts=ActorPoseReference.CaptureStable(scene,body,out var gaps,evidence:resourceBefore);
            if(parts.Length==0||stamp!=SceneMutationStamp.Read())
            {outcome="actor_capture_unstable_or_empty";return;}
            var compoundBefore=ActorPoseReference.CaptureCompound(scene,body,parts,resourceBefore,gaps);
            // Same observed object handles as the pose capture. Read the
            // real run/binding once per owner; equipment's local tree does
            // not attest the external anchor or the skin palette chain.
            var owners=new System.Collections.Generic.HashSet<uint>();
            int runWork=0,runTrees=0,runMissing=0,runRefused=0;
            var localRanges=new System.Collections.Generic.Dictionary<uint,PoseRangeLink>();
            double runTranslation=0,runGain=0;
            foreach(var part in parts)
            {
                if(!owners.Add(part.Object))continue;
                if(CX.Alloy.Db.DbAnim.TryAnimationHierarchy(new CX.Alloy.Db.DbId(part.Object),
                    ref runWork,65536,out var tree))
                {
                    runTrees++;runMissing+=tree.MissingChannels;
                    foreach(var link in tree.Links)localRanges.Add(link.Part,link);
                    runTranslation=Math.Max(runTranslation,tree.MaxTranslation);
                    runGain=Math.Max(runGain,tree.MaxGain);
                }
                else runRefused++;
            }
            int skinWork=0,skinTrees=0,skinRefused=0,skinSlots=0,skinStitched=0,skinPublished=0;
            double skinRadius=0,declaredSkinRadius=0;
            int declaredSkin=0,declaredSkinRefused=0,declaredWork=0;
            int rigidWork=0,declaredRigid=0,declaredRigidRefused=0;
            double declaredRigidRadius=0;
            // No live full-interval attachment gains yet. Direct body
            // local reference only; no sampled edge becomes a declaration.
            var attachmentRanges=new System.Collections.Generic.Dictionary<uint,CX.Alloy.Db.DeclaredAttachmentRange>();
            int anchorWork=0,anchorTrees=0,anchorRefused=0,boneAnchors=0,boneAnchorRefused=0;
            int attachmentObserved=0,attachmentRefused=0,attachmentOpaque=0;
            foreach(var part in parts)
            {
                var id=new CX.Alloy.Db.DbId(part.Part);
                if(!CX.Alloy.Db.SceneDb.Parts.Valid(id))continue;
                int p=id.Index;
                bool anchored=CX.Alloy.Db.DbAnim.TryCommonAnchor(scene,body,id,ref anchorWork,65536,out var partAnchor);
                if(anchored)
                {
                    anchorTrees++;
                    if(CX.Alloy.Db.DbAnim.TryAttachmentDependencies(body,partAnchor,ref anchorWork,65536,
                        out var deps))
                    {
                        attachmentObserved++;
                        if(!deps.DeclaredScaleCandidate)attachmentOpaque++;
                    }
                    else attachmentRefused++;
                }
                else anchorRefused++;
                if(CX.Alloy.Db.SceneDb.PartBoneBase[p]<0)
                {
                    if(anchored&&CX.Alloy.Db.DbAnim.TryRigidLocalRadius(id,ref rigidWork,262144,out var rigid)&&
                        CX.Alloy.Db.DbAnim.TryDeclaredAnchorRadius(body,partAnchor,rigid.Radius,1,
                            localRanges,attachmentRanges,ref declaredWork,65536,out double rr))
                    {declaredRigid++;declaredRigidRadius=Math.Max(declaredRigidRadius,rr);}
                    else declaredRigidRefused++;
                    continue;
                }
                if(!CX.Alloy.Db.DbAnim.TrySkinInfluenceChains(id,ref skinWork,262144,out var observed))
                {skinRefused++;continue;}
                skinTrees++;skinSlots+=observed.Chains.Length;
                if(observed.Stitched)skinStitched++;
                if(observed.Published)skinPublished++;
                bool complete=true;
                var influenceRadii=new double[observed.Chains.Length];
                int influenceIndex=0;
                foreach(var chain in observed.Chains)
                {
                    skinRadius=Math.Max(skinRadius,chain.BindRadius);
                    if(chain.Parts.Length!=0&&CX.Alloy.Db.DbAnim.TryCommonAnchor(scene,body,
                        new CX.Alloy.Db.DbId(chain.Parts[0]),ref anchorWork,65536,out var anchor))
                    {
                        boneAnchors++;
                        // Only a chain entirely inside the actor's active
                        // run has declared local ranges. A sampled attachment
                        // factor is NOT a continuous edge bound.
                        if(!CX.Alloy.Db.DbAnim.TryDeclaredLocalInfluence(body,chain,anchor,localRanges,
                            ref declaredWork,65536,out influenceRadii[influenceIndex]))complete=false;
                    }
                    else {boneAnchorRefused++;complete=false;}
                    influenceIndex++;
                }
                if(complete&&PosedIntervalReference.WeightedRadius(influenceRadii,observed.WeightUpper,0,out double radius))
                {declaredSkin++;declaredSkinRadius=Math.Max(declaredSkinRadius,radius);}
                else declaredSkinRefused++;
            }
            System.Numerics.Vector3 lo=new(float.MaxValue),hi=new(float.MinValue);
            foreach(var part in parts)
            {
                if(!CameraRegionalSweep.Bounds(part.Center,part.Center,part.Radius,out var a,out var b))
                {outcome="invalid_actor_bounds";return;}
                lo=System.Numerics.Vector3.Min(lo,a);hi=System.Numerics.Vector3.Max(hi,b);
            }
            var pointChord=new NativeRootChord(root,root);
            System.Numerics.Vector3 compoundLo=default,compoundHi=default;
            bool pointRegion=compoundBefore!=null&&CompoundSweepReference.Bounds(body.Value,compoundBefore,camera,
                pointChord,out compoundLo,out compoundHi);
            if(pointRegion)
            {
                lo=System.Numerics.Vector3.Min(lo,compoundLo);
                hi=System.Numerics.Vector3.Max(hi,compoundHi);
            }
            // One existing cold capture, extended to cover every potential
            // bounded slide. Desired position is a hypothetical target, not
            // an attested future native route.
            Vector3 finiteTarget=new CNWCCreature(actor).DesiredPos;
            bool finiteRegion=compoundBefore!=null&&compoundBefore.Root==root&&
                SampledFiniteMovement.Bounds(compoundBefore,camera,finiteTarget,null,out var finiteLo,out var finiteHi);
            if(finiteRegion)
            {
                // Explicit second call for definite assignment: no use of
                // bounds from the failed/short-circuited condition.
                if(SampledFiniteMovement.Bounds(compoundBefore!,camera,finiteTarget,null,out var aLo,out var aHi))
                {lo=Vector3.Min(lo,aLo);hi=Vector3.Max(hi,aHi);}
                else finiteRegion=false;
            }
            var world=new SceneSpatialReference((ulong)key.ControllerEpoch,scene,lo,hi);
            var revision=world.Refresh(physical:true);
            if(revision==default||stamp!=SceneMutationStamp.Read())
            {outcome="point_world_unstable";return;}
            var scratch=new SpatialTriangle[1024];
            var sample=world.ReviewActorSample(revision,body.Value,parts,gaps,scratch,65536);
            var resourceAfter=new System.Collections.Generic.List<ActorPoseReference.SkinIdentity>();
            var recapture=ActorPoseReference.CaptureStable(scene,body,out var afterGaps,evidence:resourceAfter);
            var compoundAfter=ActorPoseReference.CaptureCompound(scene,body,recapture,resourceAfter,afterGaps);
            var compound=compoundBefore!=null&&compoundAfter!=null&&compoundBefore.Same(compoundAfter)
                ?compoundAfter:null;
            if(stamp!=SceneMutationStamp.Read()||before!=CX.Alloy.Db.SceneDb.Objects.MarkClock||
                gaps!=afterGaps||!parts.AsSpan().SequenceEqual(recapture)||
                !System.Linq.Enumerable.SequenceEqual(resourceBefore,resourceAfter)||
                !CurrentCoordinated(actor,area)||_coordKey!=key||
                _coordinated.State.Input!=input||new CNWCObject(actor).Position!=root)
            {outcome="recapture_or_owner_changed";return;}
            var poseAfter=CX.Alloy.Db.DbAnim.ReadTemporalPose(body);
            long attachmentAfter=CX.Alloy.Db.DbAnim.AttachmentRevision;
            if(poseBefore!=poseAfter||attachmentBefore!=attachmentAfter)
            {outcome="pose_or_attachment_changed";return;}
            var compoundPoint=pointRegion&&compound!=null?
                world.ReviewCompound(revision,body.Value,compound,camera,pointChord,scratch,65536):
                CompoundSweepResult.Unknown();
            var compoundChord=CompoundSweepResult.Unknown();
            var association=!AttachmentContinuity.Same(attachmentBefore,attachmentAfter)?TemporalPoseResult.Changed:
                _temporal.Associate(key,input,frame,Environment.CurrentManagedThreadId,PoseTemporalClock.Next(),
                    scene.Value,body.Value,root,poseAfter);
            var integrated=IntegratedSkinTemporal.Review(association,poseAfter,parts,resourceAfter,gaps);
            int executedWork=0;
            bool executedRange=CX.Alloy.Db.DbAnim.TryExecutedSkinRange(integrated,poseAfter,parts,resourceAfter,
                ref executedWork,262144,out var executed);
            int rigidExecutedWork=0,rigidExecuted=0,rigidExecutedRefused=0;
            double rigidExecutedRadius=0;
            foreach(var part in parts)
            {
                var id=new CX.Alloy.Db.DbId(part.Part);
                if(!CX.Alloy.Db.SceneDb.Parts.Valid(id)||CX.Alloy.Db.SceneDb.PartBoneBase[id.Index]>=0)continue;
                if(CX.Alloy.Db.DbAnim.TryExecutedRigidRange(association,poseAfter,id,
                    ref rigidExecutedWork,262144,out var rigidBound))
                {rigidExecuted++;rigidExecutedRadius=Math.Max(rigidExecutedRadius,rigidBound.Radius);}
                else rigidExecutedRefused++;
            }
            int unifiedWork=0;
            var unified=CX.Alloy.Db.DbAnim.TryUnifiedEnvelope(association,poseAfter,parts,resourceAfter,gaps,
                ref unifiedWork,262144,out var envelope,numeric:true);
            var shapes=new System.Collections.Generic.List<ChordPart>();
            var endpoints=CX.Alloy.Db.DbAnim.ReviewPoseEndpoints(association,poseAfter,out var endpoint,forward:true,finalShapes:shapes);
            var chordReview=ChordReference.Unknown(gaps);
            GeometryRevision chordRevision=default;
            var chordShapes=System.Runtime.InteropServices.CollectionsMarshal.AsSpan(shapes);
            bool chordObserved=_temporal.TryTakeChord(key,input,poseAfter,out var chord);
            if(chordObserved&&endpoints==CX.Alloy.Db.PoseEndpointResult.ObservedEndpoints&&endpoint.AfterRoot==root&&
                endpoint.BeforeRoot==root&&ChordReference.Bounds(chord,chordShapes,out var chordLo,out var chordHi))
            {
                // Final-pose translated counterfactual, NOT the native trajectory.
                // Capture its entire region independently of the point query.
                var chordWorld=new SceneSpatialReference((ulong)key.ControllerEpoch,scene,chordLo,chordHi);
                chordRevision=chordWorld.Refresh();
                if(chordRevision!=default&&stamp==SceneMutationStamp.Read())
                    chordReview=chordWorld.ReviewObservedChord(chordRevision,body.Value,chord,chordShapes,gaps,scratch,65536);
            }
            // A separate region for this counterfactual, not a claim that
            // the observed root chord was a straight native trajectory.
            GeometryRevision compoundChordRevision=default;
            if(chordObserved&&compound!=null&&chord.End==root&&
                CompoundSweepReference.Bounds(body.Value,compound,camera,chord,out var sweepLo,out var sweepHi))
            {
                var sweepWorld=new SceneSpatialReference((ulong)key.ControllerEpoch,scene,sweepLo,sweepHi);
                compoundChordRevision=sweepWorld.Refresh();
                if(compoundChordRevision!=default&&stamp==SceneMutationStamp.Read())
                    compoundChord=sweepWorld.ReviewCompound(compoundChordRevision,body.Value,compound,camera,chord,scratch,65536);
            }
            if(stamp!=SceneMutationStamp.Read()||!CurrentCoordinated(actor,area)||_coordKey!=key||
                _coordinated.State.Input!=input||new CNWCObject(actor).Position!=root||
                poseAfter!=CX.Alloy.Db.DbAnim.ReadTemporalPose(body)||
                attachmentAfter!=CX.Alloy.Db.DbAnim.AttachmentRevision)
            {outcome="final_observation_changed";return;}
            SampledFinitePlan? finitePlan=null;
            if(finiteRegion&&compound!=null&&new CNWCCreature(actor).DesiredPos==finiteTarget)
            {
                // A previous root is only a hypothetical witness for the
                // current frozen pose. The recovery solver must independently
                // check it against all supplied body/barrier pairs.
                Vector3? witness=null;
                if(chordObserved&&chord.End==root&&
                    SampledFiniteMovement.Bounds(compound,camera,finiteTarget,chord.Start,out var wLo,out var wHi)&&
                    Vector3.Min(lo,wLo)==lo&&Vector3.Max(hi,wHi)==hi)witness=chord.Start;
                finitePlan=world.ReviewSampledFiniteMovement(revision,compound,camera,finiteTarget,witness,scratch,65536);
                if(stamp!=SceneMutationStamp.Read()||!CurrentCoordinated(actor,area)||_coordKey!=key||
                    _coordinated.State.Input!=input||new CNWCObject(actor).Position!=root||
                    new CNWCCreature(actor).DesiredPos!=finiteTarget||
                    poseAfter!=CX.Alloy.Db.DbAnim.ReadTemporalPose(body)||
                    attachmentAfter!=CX.Alloy.Db.DbAnim.AttachmentRevision)
                {outcome="finite_plan_observation_changed";return;}
            }
            var interval=new ActorMotionReview(ActorMotionContact.Unknown,
                sample.Gaps|GeometryGap.Dynamic|GeometryGap.SceneInventory,0);
            double ms=System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            long bytes=GC.GetAllocatedBytesForCurrentThread()-allocated;
            var physical=world.Physical;
            var result=new CoordinatedGeometrySample(identity,frame,revision,parts.Length,sample,interval,ms,bytes)
                { Physical=physical,Compound=compound,CompoundPoint=compoundPoint,CompoundChord=compoundChord,FinitePlan=finitePlan };
            if(!_coordinated.AttachGeometry(key,input,result))
            {outcome="association_refused";return;}
            outcome="attached";
            var handoff=_coordinated.State.Handoff;
            GeometryLog($"event=handoff_review input={input} capture={capture} gaps={handoff.Gaps} legacy={handoff.Legacy} edits={_coordinated.State.ObservedEdits} replacement={handoff.ReplacementEnabled} finite_slide={finitePlan?.Slide.Kind} finite_recovery={finitePlan?.Recovery?.Kind} finite_candidates={finitePlan?.Candidates} finite_work={finitePlan?.Work} finite_authority=false");
            GeometryLog($"event=actor_geometry capture={capture} point_revision={revision.Revision} compound_point={compoundPoint.Kind} compound_point_contacts={compoundPoint.Contacts} compound_camera_end={compoundPoint.CameraEndOverlap} compound_point_work={compoundPoint.Work} compound_point_gaps={compoundPoint.Gaps} compound_chord_revision={compoundChordRevision.Revision} compound_chord={compoundChord.Kind} compound_chord_contacts={compoundChord.Contacts} compound_chord_work={compoundChord.Work} compound_chord_gaps={compoundChord.Gaps} compound_observed={compound!=null} compound_numeric={compound?.Numeric??0} compound_direct={compound?.Direct??0} compound_composed={compound?.Composed??0} compound_independent={compound?.Independent??0} compound_effects={compound?.Effects??0} compound_unknown={compound?.Unclassified??0} compound_work={compound?.Work??0} compound_gaps={compound?.Gaps??(GeometryGap.SceneInventory|GeometryGap.Dynamic|GeometryGap.DrawBounds)} physical_observed={physical.Observed} physical_faces={physical.Faces} physical_exact_draw={physical.ExactDrawMatches} physical_surface_ids={physical.SurfaceIds} physical_missing_primary_tiles={physical.MissingTiles} physical_work={physical.Work} physical_gaps={physical.Gaps} chord_revision={chordRevision.Revision} epoch={key.ControllerEpoch} actor={key.Actor:x8} area={key.Area:x8} input={input} frame={frame} scene={scene.Value:x8} body={body.Value:x8} parts={parts.Length} sampled_contact={sample.Contact} interval={interval.Contact} gaps={interval.Gaps} work={sample.Work} local_run_trees={runTrees} local_run_refused={runRefused} local_run_missing={runMissing} local_translation={runTranslation:F4} local_gain={runGain:F4} run_work={runWork} skin_trees={skinTrees} skin_refused={skinRefused} skin_slots={skinSlots} skin_stitched={skinStitched} skin_published={skinPublished} skin_bind_radius={skinRadius:F4} skin_work={skinWork} anchor_trees={anchorTrees} anchor_refused={anchorRefused} bone_anchors={boneAnchors} bone_anchor_refused={boneAnchorRefused} anchor_work={anchorWork} declared_skin={declaredSkin} declared_skin_refused={declaredSkinRefused} declared_skin_radius={declaredSkinRadius:F4} declared_work={declaredWork} declared_rigid={declaredRigid} declared_rigid_refused={declaredRigidRefused} declared_rigid_radius={declaredRigidRadius:F4} rigid_work={rigidWork} temporal={association} integrated_skin={integrated} executed_range={executedRange} executed_from={executed.From:R} executed_to={executed.To:R} executed_local_radius={executed.Radius:F4} executed_work={executedWork} executed_rigid={rigidExecuted} executed_rigid_refused={rigidExecutedRefused} executed_rigid_world_radius={rigidExecutedRadius:F4} executed_rigid_work={rigidExecutedWork} unified={unified} unified_skin={envelope.SkinParts} unified_rigid={envelope.RigidParts} unified_radius={envelope.Radius:F4} unified_numeric_sample={envelope.NumericSample} unified_sample_radius={envelope.SampleRadius:F4} unified_sample_covered={envelope.NumericSample&&envelope.SampleRadius<=envelope.Radius} unified_work={unifiedWork} endpoints={endpoints} endpoint_before_radius={endpoint.BeforeRadius:F4} endpoint_after_radius={endpoint.AfterRadius:F4} endpoint_parts={endpoint.Parts} endpoint_work={endpoint.Work} forward_rigid={endpoint.Forward.RigidParts} forward_radius={endpoint.Forward.RigidRadius:F4} graft_rigid={endpoint.Forward.GraftRigidParts} graft_skin={endpoint.Forward.GraftSkinParts} graft_cross={endpoint.Forward.CrossInfluences} graft_ideal_radius={endpoint.Forward.GraftIdealRadius:F4} forward_work={endpoint.Forward.Work} endpoint_clip_covered={endpoints==CX.Alloy.Db.PoseEndpointResult.ObservedEndpoints&&unified==CX.Alloy.Db.UnifiedEnvelopeResult.ObservedInventory&&Math.Max(endpoint.BeforeRadius,endpoint.AfterRadius)<=envelope.Radius} chord_observed={chordObserved} chord_start={chord.Start} chord_end={chord.End} chord_final_pose_reference={chordReview.Contact} chord_gaps={chordReview.Gaps} chord_first={chordReview.FirstImpact:R} chord_work={chordReview.Work} chord_parts={chordReview.Parts} chord_max_part_radius={chordReview.MaxPartRadius:F4} chord_common_radius={chordReview.CommonRadius:F4} body_translation={chordReview.Body.Disposition} body_initial_contacts={chordReview.Body.InitialContacts} body_relief_contacts={chordReview.Body.ReliefContacts} body_new_contacts={chordReview.Body.NewContacts} body_box_complete={chordReview.Precision.Complete} body_box_parts={chordReview.Precision.Parts} body_box_initial={chordReview.Precision.Initial} body_box_impact={chordReview.Precision.Impact} body_sphere_only={chordReview.Precision.SphereOnly} swept_reference=NotDeclared pose_begin={poseAfter.Begin} pose_end={poseAfter.End} pose_steps={poseAfter.Attempts} pose_writers={poseAfter.Writers} run_generation={poseAfter.RunGeneration} attachment_revision={poseAfter.AttachmentRevision} attach_observed={attachmentObserved} attach_refused={attachmentRefused} attach_opaque={attachmentOpaque} capture_ms={ms:F3} capture_bytes={bytes} legacy={_coordinated.State.Legacy}");
        }
        catch(Exception ex){outcome="exception_"+ex.GetType().Name;}
        finally
        {
            _geometryBusy=false;
            if(capture>0&&outcome!="attached")
                GeometryLog($"event=actor_geometry_status capture={capture} input={input} frame={frame} scene={scene.Value:x8} body={body.Value:x8} status={outcome}");
        }
    }
    private static void BeginCoordinated(nint actor,nint area,uint actorId,uint areaId,
        DriveInputAssociation input,bool filteredStop,GroundInputChoice? legacyInput)
    {
        try
        {
            long epoch=_deliveryReady?StableControllerEpoch():0;
            var key=new CoordinatedKey(actorId,areaId,actor,area,epoch);
            var intent=filteredStop&&!input.Held?CoordinatedIntent.FilteredStop:
                input.Active?CoordinatedIntent.Active:CoordinatedIntent.Released;
            if(!_coordinated.Input(key,input.Serial,intent)){RevokeCoordinated();return;}
            _coordKey=key;
            if(legacyInput is { } choice)_coordinated.RecordInputFilter(key,input.Serial,choice);
            ObserveDrainIntent(key,input,intent);
            _temporal.Begin(key,input.Serial,CX.Alloy.Db.RenderSnapshot.FrameSeq,
                Environment.CurrentManagedThreadId,PoseTemporalClock.Next());
            if(_coordRows<CoordLimit)CoordLog($"event=input input={input.Serial} actor={actorId:x8} area={areaId:x8} epoch={epoch} intent={intent} legacy={_coordinated.State.Legacy} blockers={_coordinated.State.Blockers}");
        }
        catch(Exception){RevokeCoordinated();}
    }
    private static bool CurrentCoordinated(nint actor,nint area)
    {
        if(!_coordKey.Valid||actor!=_coordKey.ActorAddress||area!=_coordKey.AreaAddress||
            !_deliveryReady||_coordKey.ControllerEpoch!=StableControllerEpoch())return false;
        // Reacquire the current player and area before reading their fields.
        return CameraService.PlayerCreature()==actor&&new CNWCObject(actor).AreaPtr==area&&
            new CNWCObject(actor).Id==_coordKey.Actor&&new CNWCArea(area).Id==_coordKey.Area;
    }
    private static void SampleCoordinatedClient()
    {
        try
        {
            if(!_coordKey.Valid)return;
            var scope=_client;
            if(!CurrentCoordinated(scope.Actor,scope.Area)||scope.Input.Serial!=_coordinated.State.Input)
            {RevokeCoordinated();return;}
            var c=new CNWCCreature(scope.Actor);
            var o=new CNWCObject(scope.Actor);
            WalkBoundary sample=new(o.Position,c.DesiredPos,(long)c.WaypointCount,c.Waypoints,
                c.WaypointCursor,c.Driving,c.PathFromServer,(long)c.CorrectionMs);
            ObserveDrainClient(sample,o.Animation,WalkBoundaryEvidence.None);
            if(_coordinated.Sample(_coordKey,sample,o.Animation)&&_coordRows<CoordLimit)
                CoordLog($"event=client_readback input={scope.Input.Serial} phase={_coordinated.State.Phase} actual={sample.Actual} desired={sample.Desired} count={sample.Count} driving={sample.Driving} server={sample.Server} correction={sample.Correction} animation={o.Animation}");
        }
        catch(Exception){RevokeCoordinated();}
    }
    // Only an exact synchronous command scope may attribute legacy edits.
    // Walks outside it remain in the existing residual observations.
    internal static long LegacyWalkInput(nint actor,nint area)
    {
        long token=_commandBoundary.Token;
        return token>0&&_client.Actor==actor&&_client.Area==area&&
            _client.Input.Serial==token&&_coordinated.State.Input==token?token:0;
    }
    internal static void NoteCoordinatedWalk(nint actor,nint area,in WalkBoundary before,
        in WalkBoundary prepared,in WalkBoundary native,in WalkBoundary final,
        long legacyInput,LegacyCorrectionGroup edits)
    {
        try
        {
            if(!_coordKey.Valid)return;
            if(!CurrentCoordinated(actor,area)){RevokeCoordinated();return;}
            var e=NativeWalkBoundary.Compare(before,prepared,native,final);
            bool desiredEdited=native.Desired!=final.Desired;
            // The walk can be outside the keyboard call. Never silently
            // attribute it to the most recent remembered input.
            if(_client.Actor==actor&&_client.Area==area&&_client.Input.Serial==_coordinated.State.Input)
                _temporal.WalkObserved(_coordKey,_client.Input.Serial,CX.Alloy.Db.RenderSnapshot.FrameSeq,
                    Environment.CurrentManagedThreadId,PoseTemporalClock.Next(),before,prepared,native,final);
            else _temporal=default;
            if(legacyInput>0&&legacyInput==LegacyWalkInput(actor,area))
                _coordinated.RecordWalkEffects(_coordKey,legacyInput,edits);
            int animation=new CNWCObject(actor).Animation;
            ObserveDrainClient(final,animation,e,prepared.Actual,native.Actual);
            if(_coordinated.Sample(_coordKey,final,animation,e,desiredEdited)&&_coordRows<CoordLimit)
                CoordLog($"event=walk_readback input={_coordinated.State.Input} phase={_coordinated.State.Phase} evidence={e} desired_edited={desiredEdited} actual={final.Actual} count={final.Count} driving={final.Driving} correction={final.Correction} animation={animation}");
        }
        catch(Exception){RevokeCoordinated();}
    }
}
#endif
