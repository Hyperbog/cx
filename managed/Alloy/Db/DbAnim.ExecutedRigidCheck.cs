#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;
using CX.Alloy.Mdl;
using CX.Framework;
using CX.Services.WorldCollision;

namespace CX.Alloy.Db;

public static unsafe partial class DbAnim
{
    private static bool DeclaredMixedSweep(DbId scene,DbId actor,DbId item,TemporalPoseStamp pose,
        UnifiedEnvelope envelope,GeometryGap gaps)
    {
        if(!envelope.NumericSample||envelope.Radius<=0)return false;
        float r=(float)envelope.Radius;
        var rev=new GeometryRevision(941,scene.Value,1);
        var store=new CameraSpatialStore(rev.Session,rev.Scene,new(-4*r-2),new(4*r+2));
        // Fixture triangle and route only. Envelope values are from the
        // actual executed mixed scene; continuous radius is a declaration.
        var wall=new MotionTriangle(new(-.5f*r,-r,-r),new(-.5f*r,r,-r),new(-.5f*r,0,r));
        uint obj=actor.Value^0x80000000u;
        if(obj==0||obj==item.Value)return false;
        if(!store.Reset(rev,new[]{new SpatialTriangle(obj,1,0,wall,0)},0))return false;
        var key=new ActorPoseKey(rev.Session,scene.Value,actor.Value,(ulong)pose.RunGeneration,(ulong)pose.End);
        var declaration=new DeclaredEnvelopeSweep(key,new(-3*r,0,0),Vector3.Zero,
            envelope.Radius,envelope.SampleRadius,envelope.Radius,true,true);
        uint[] owners={actor.Value,item.Value};
        var result=UnifiedSweepReference.Review(store,rev,declaration,owners,gaps,new SpatialTriangle[4],10000);
        return result.Contact==UnifiedSweepContact.PotentialImpact&&result.Gaps!=0&&
            result.FirstImpact>0&&result.FirstImpact<1;
    }

    private static void CheckConditionalTurn(Checker check)
    {
        var track=new ControllerTrack{Type=CtlOrientation,Columns=4,Times=new[]{0f,1f},
            Values=new[]{0f,0f,0f,1f,0f,0f,.70710678f,.70710678f}};
        var old=new Quaternion(0,0,0,1.01f);int work=0;
        bool ok=ConditionalTurnRange.Gain(track.Times,track.Values,old,ref work,65536,out double gain);
        check.Expect(ok&&gain>1&&gain<100,"conditional turn reference");
        if(!ok)return;
        for(int i=0;i<=256;i++)
        {
            var q=Slerp(old,SampleQuat(track,i/256f),1f);
            check.Expect(FloatContainment.AffineMagnitude(Matrix4x4.CreateFromQuaternion(q),out var m)&&m.Gain<=gain,
                "actual changing quaternion and full-weight escape within conditional range");
        }
    }

    internal static bool ExecutedRigidCheck(ExtenderLog log)
    {
        var check=new Checker(log,"ExecutedRigidCheck");
        DbId scene=SceneDb.Scenes.Alloc(),actor=default,item=default;
        int ar=-1,ir=-1,ap=-1,ip=-1,recipeA=-1,recipeI=-1,sr=-1,sp=-1,recipeS=-1;
        try
        {
            SceneDb.SceneIsWorld[scene.Index]=true;SetSceneGate(scene,true);
            ModelDef RigidModel()
            {
                var m=StitchBody(true);
                m.Nodes[2].Skin=null;m.Nodes[2].Kind=NodeKind.TriMesh;
                return m;
            }
            ControllerTrack[] Tracks(float scale)=>new[]{
                new ControllerTrack{Type=CtlPosition,Columns=3,Times=new[]{0f,1f},Values=new[]{0f,0f,0f,2f,0f,0f}},
                new ControllerTrack{Type=CtlOrientation,Columns=4,Times=new[]{0f},Values=new[]{0f,0f,0f,1f}},
                new ControllerTrack{Type=CtlScale,Columns=1,Times=new[]{0f},Values=new[]{scale}}};
            var body=RigidModel();body.Anims=Chain().Anims;
            body.Nodes[1].Kind=NodeKind.Skin;body.Nodes[1].Skin=MapBone();
            body.Nodes[1].Mesh=Ring(new Vector3(0,1.3456f,0),Vector3.UnitZ,Vector3.UnitX,1f);
            body.Anims[0].Nodes[0].Controllers=Tracks(2);
            body.Anims[0].Nodes[1].Controllers=Tracks(1);
            body.Anims[0].Nodes[2].Name="askin";body.Anims[0].Nodes[2].Parent=0;
            body.Anims[0].Nodes[2].Controllers=Tracks(1);
            actor=Subject(body,scene,out int af);
            var equipment=RigidModel();equipment.Nodes[2].Mesh!.Positions[2]=new(0,1.2345f,0);
            item=Subject(equipment,scene,out int inf);
            if(actor.IsNull||item.IsNull)return false;
            foreach(var obj in new[]{actor,item})
            {
                int o=obj.Index,f=SceneDb.ObjPartFirst[o];
                SceneDb.ObjKindOf[o]=ObjKind.Model;SceneDb.HitObjClass[o]=obj==actor?HitTest.ClassCharacter:(byte)0;
                SceneDb.ObjSeamFlags[o]=0;SceneDb.TextOffsetBehavior[o]=0;SceneDb.ObjFacade[o]=0;
                SceneDb.SetAttachTo(o,default);SceneDb.SetAttachPart(o,-1);
                SceneDb.PartParent[f+2]=f;
                for(int p=f;p<f+3;p++){SceneDb.PartRecipe[p]=-1;SceneDb.PartMtr[p]=null;SceneDb.PartMeshDef[p]=SceneDb.PartModel[p]!.Nodes[SceneDb.PartNode[p]].Mesh;}
                ScanTree(o);
            }
            ap=af+2;ip=inf+2;sp=af+1;
            sr=MeshArena.Acquire(body.Nodes[1].Mesh!,body.Nodes[1].Skin);
            recipeS=DrawRecipe.FlagsForCheck(RecipeFlag.Skinned);
            if(sr<0||recipeS<0)return false;
            DrawRecipe.RangeForCheck(recipeS,sr);DrawRecipe.Assign(sp,recipeS);
            ar=MeshArena.Acquire(body.Nodes[2].Mesh!);ir=MeshArena.Acquire(equipment.Nodes[2].Mesh!);
            recipeA=DrawRecipe.FlagsForCheck(RecipeFlag.None);recipeI=DrawRecipe.FlagsForCheck(RecipeFlag.None);
            if(ar<0||ir<0||recipeA<0||recipeI<0)return false;
            DrawRecipe.RangeForCheck(recipeA,ar);DrawRecipe.RangeForCheck(recipeI,ir);
            DrawRecipe.Assign(ap,recipeA);DrawRecipe.Assign(ip,recipeI);
            SceneDb.SetAttachTo(item.Index,actor);SceneDb.SetAttachPart(item.Index,af);
            SceneDb.ObjScale[item.Index]=2;SetVisualScale(actor,3,0);
            Moved(actor.Index);ComposeObject(actor);Moved(item.Index);ComposeObject(item);
            if(PlayAnimationCore(actor,"wave",1,RunFlags.NoFadeIn,.1f)==0)return false;
            // Seed an actual composed old pose outside the new clip hull.
            // The old palette is solved from that pose, not the new keys.
            SceneDb.PartPos[af]=new Vector3(20,0,0);
            Moved(actor.Index);ComposeObject(actor);Moved(item.Index);ComposeObject(item);
            SkinObject(actor);
            check.Expect(ArmPoseEndpoints(scene,actor),"arm actual endpoint capture");
            var key=new CoordinatedKey(1,2,3,4,5);long frame=RenderSnapshot.FrameSeq;
            int thread=Environment.CurrentManagedThreadId;
            var review=new NativePoseTemporalReview();
            review.Begin(key,1,frame,thread,PoseTemporalClock.Next());
            review.Walk(key,1,frame,thread,PoseTemporalClock.Next(),Vector3.Zero,WalkBoundaryEvidence.NativeNoProgress,false);
            _frame++;AnimateOneExternal(actor,.05f);
            var pose=ReadTemporalPose(actor);
            var association=review.Associate(key,1,frame,thread,PoseTemporalClock.Next(),scene.Value,actor.Value,Vector3.Zero,pose);
            int work=0;
            bool pivot=TryExecutedEyeAnchorRange(actor,SceneDb.Parts.IdAt(ap),pose,ref work,65536,out var anchor);
            check.Expect(pivot&&anchor.ModelLocalRadius>=2&&anchor.MissingChannels==0&&
                anchor.Pose==pose&&anchor.Part==SceneDb.Parts.IdAt(ap).Value,
                $"executed eye anchor range {pivot} {anchor}");
            work=0;
            check.Expect(!TryExecutedEyeAnchorRange(actor,SceneDb.Parts.IdAt(ip),pose,ref work,65536,out _),
                "foreign pivot refused");
            if(check.Ok)log.Info("EFP_EXECUTED_EYE_ANCHOR_SCENE_PASS (actual bound run, synthetic selected pivot, retrospective only)");
            work=0;
            bool direct=TryExecutedRigidRange(association,pose,SceneDb.Parts.IdAt(ap),ref work,65536,out var a);
            check.Expect(direct&&a.Radius>=2+2*a.Mesh.Radius,$"direct rigid executed range {direct} {a.Radius:R} {association}");
            work=0;var id=SceneDb.Parts.IdAt(ip);
            bool attached=TryExecutedRigidRange(association,pose,id,ref work,65536,out var b);
            check.Expect(attached&&b.Radius>=2+6*b.Mesh.Radius&&b.Radius<2+6*b.Mesh.Radius+.0001,
                $"independent scale resets animated anchor gain {attached} radius={b.Radius:R} mesh={b.Mesh.Radius:R}");
            var resources=new System.Collections.Generic.List<ActorPoseReference.SkinIdentity>();
            var parts=ActorPoseReference.CaptureStable(scene,actor,out var gaps,evidence:resources);
            work=0;
            var unified=TryUnifiedEnvelope(association,pose,parts,resources,gaps,ref work,262144,out var envelope,numeric:true);
            check.Expect(unified==UnifiedEnvelopeResult.ObservedInventory&&envelope.SkinParts==1&&
                envelope.RigidParts==2&&envelope.Radius>=b.Radius&&envelope.Radius>=a.Radius,
                $"mixed inventory {unified} skin={envelope.SkinParts} rigid={envelope.RigidParts} gaps={gaps} parts={parts.Length}");
            check.Expect(envelope.NumericSample&&envelope.SampleRadius>0&&envelope.SampleRadius<=envelope.Radius,
                $"effective CPU numerical sample {envelope.NumericSample} sample={envelope.SampleRadius:R} clip={envelope.Radius:R}");
            var shapes=new System.Collections.Generic.List<ChordPart>();
            var endpoints=ReviewPoseEndpoints(association,pose,out var pair,forward:true,finalShapes:shapes);
            check.Expect(endpoints==PoseEndpointResult.ObservedEndpoints&&pair.Parts==3&&
                pair.BeforeRadius>20&&pair.BeforeRadius>envelope.Radius&&
                pair.AfterRadius<=envelope.Radius&&pair.From==.1f&&pair.To==.1f+.05f,
                $"actual old pose outside clip {endpoints} before={pair.BeforeRadius:R} after={pair.AfterRadius:R} clip={envelope.Radius:R}");
            check.Expect(pair.Forward.RigidParts==1&&pair.Forward.RigidRadius>20&&pair.Forward.GraftSkinParts==0,
                $"conditional direct rigid range includes old pose {pair.Forward}");
            if(check.Ok)log.Info("EFP_FORWARD_RIGID_INTERVAL_SCENE_SELFCHECK_PASS (actual old pose, supported scalar/vector and constant-key orientation, rounded hierarchy)");
            check.Expect(ReviewPoseEndpoints(TemporalPoseResult.MissingWalk,pose,out _)==PoseEndpointResult.TemporalRefused,
                "unassociated endpoint refusal");
            check.Expect(ReviewPoseEndpoints(association,pose with { Begin=pose.Begin+1 },out _)==PoseEndpointResult.TemporalRefused,
                "wrong step token refusal");
            if(check.Ok)log.Info("EFP_ACTUAL_ENDPOINTS_SCENE_SELFCHECK_PASS (pre-step old pose outside clip, effective mixed arena and stage, post-step producer, same geometry identity)");
            check.Expect(shapes.Count==3&&shapes.Exists(x=>x.Role==ChordPartRole.Rider)&&
                shapes.TrueForAll(x=>x.Sphere.Radius<pair.AfterRadius),"effective numerical per-part envelopes");
            CheckConditionalTurn(check);
            if(check.Ok)log.Info("EFP_EFFECTIVE_CHORD_SHAPES_SCENE_SELFCHECK_PASS (actual per-part numeric arena bounds, sampled roles, actual changing quaternion sampler under conditional trig premise)");
            int numericWork=0;
            var c=body.Anims[0].Nodes[0].Controllers[0];
            check.Expect(FloatContainment.TrackMagnitude(c.Times,c.Values,3,c.Bezier,.1f,.15f,1,
                ref numericWork,65536,out double trackBound)&&
                trackBound>=2&&trackBound<2.001,"numeric track reserve");
            for(int k=0;k<=64;k++)
            {
                float time=.1f+(.15f-.1f)*k/64;
                var sample=SampleVector(c,time);
                check.Expect(Math.Abs((double)sample.X)+Math.Abs((double)sample.Y)+Math.Abs((double)sample.Z)
                    <=trackBound,"actual position sampler within numerical reference");
            }
            if(check.Ok)log.Info("EFP_NUMERIC_SAMPLE_SCENE_SELFCHECK_PASS (actual arena and stage sample, actual position sampler, no continuous authorization)");
            if(parts.Length!=3||resources.Count!=1)return false;
            check.Expect(DeclaredMixedSweep(scene,actor,item,pose,envelope,gaps),"actual mixed envelope with explicit synthetic trajectory");
            work=0;
            check.Expect(TryUnifiedEnvelope(association,pose,new[]{parts[0],parts[1]},resources,gaps,ref work,262144,out _)
                ==UnifiedEnvelopeResult.InventoryRefused,"missing captured part refusal");
            work=0;
            check.Expect(TryUnifiedEnvelope(association,pose,new[]{parts[0],parts[1],parts[1]},resources,gaps,ref work,262144,out _)
                ==UnifiedEnvelopeResult.InventoryRefused,"duplicate captured part refusal");
            work=0;
            check.Expect(TryUnifiedEnvelope(association,pose,parts,Array.Empty<ActorPoseReference.SkinIdentity>(),gaps,ref work,262144,out _)
                ==UnifiedEnvelopeResult.InventoryRefused,"missing skin resource refusal");
            work=0;
            check.Expect(TryUnifiedEnvelope(association,pose,parts,resources,gaps,ref work,1,out _)
                !=UnifiedEnvelopeResult.ObservedInventory,"aggregate budget refusal");
            // A live owner omitted from the nominal list cannot disappear.
            SceneDb.ObjAttachTo[item.Index]=default;
            work=0;
            check.Expect(TryUnifiedEnvelope(association,pose,parts,resources,gaps,ref work,262144,out _)
                ==UnifiedEnvelopeResult.InventoryRefused,"nominal and reverse rider disagreement");
            SceneDb.ObjAttachTo[item.Index]=actor;
            SceneDb.ObjSeamFlags[item.Index]|=(uint)SeamFlag.Composed;
            work=0;
            check.Expect(TryUnifiedEnvelope(association,pose,parts,resources,gaps,ref work,262144,out _)
                !=UnifiedEnvelopeResult.ObservedInventory,"unsupported graft refusal");
            SceneDb.ObjSeamFlags[item.Index]&=~(uint)SeamFlag.Composed;
            PoseWritten(item);work=0;
            check.Expect(ReviewPoseEndpoints(association,pose,out _)==PoseEndpointResult.Changed,"same-value rider writer invalidates endpoint pair");
            check.Expect(TryUnifiedEnvelope(association,pose,parts,resources,gaps,ref work,262144,out _)
                !=UnifiedEnvelopeResult.ObservedInventory,"stale rider union refusal");
            work=0;
            check.Expect(!TryExecutedRigidRange(association,pose,id,ref work,65536,out _),"same-value external pose writer refusal");
            SceneDb.SetAttachPart(item.Index,af);work=0;
            check.Expect(!TryExecutedRigidRange(association,pose,id,ref work,65536,out _),"same-anchor mutation refusal");
            if(check.Ok)log.Info("EFP_MIXED_DECLARED_SWEEP_SELFCHECK_PASS (actual mixed envelope, synthetic trajectory and triangle, no authorization)");
            if(check.Ok)log.Info("EFP_UNIFIED_ENVELOPE_SCENE_SELFCHECK_PASS (mixed actual skin and rigid arena, independent rider, missing duplicate unsupported and budget refusal)");
            if(check.Ok)log.Info("EFP_EXECUTED_RIGID_RANGE_SCENE_SELFCHECK_PASS (actual step and compose, rigid arena, independent rider gain, writer and anchor refusal)");
            return check.Ok;
        }
        finally
        {
            ResetPoseEndpoints();
            if(sp>=0&&SceneDb.Parts.LiveAt(sp))DrawRecipe.Assign(sp,-1);
            if(recipeS>=0){DrawRecipe.RangeForCheck(recipeS,-1);DrawRecipe.ReleaseForCheck(recipeS);}
            if(sr>=0)MeshArena.Release(sr);
            if(ap>=0&&SceneDb.Parts.LiveAt(ap))DrawRecipe.Assign(ap,-1);
            if(ip>=0&&SceneDb.Parts.LiveAt(ip))DrawRecipe.Assign(ip,-1);
            if(recipeA>=0){DrawRecipe.RangeForCheck(recipeA,-1);DrawRecipe.ReleaseForCheck(recipeA);}
            if(recipeI>=0){DrawRecipe.RangeForCheck(recipeI,-1);DrawRecipe.ReleaseForCheck(recipeI);}
            if(ar>=0)MeshArena.Release(ar);if(ir>=0)MeshArena.Release(ir);
            if(SceneDb.Objects.Valid(item)){SceneDb.SetAttachTo(item.Index,default);Drop(item);}
            if(SceneDb.Objects.Valid(actor))Drop(actor);
            if(SceneDb.Scenes.Valid(scene))SceneDb.Scenes.Free(scene);
        }
    }
}
#endif
