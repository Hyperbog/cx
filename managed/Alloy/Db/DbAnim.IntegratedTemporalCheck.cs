#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Numerics;
using CX.Framework;
using CX.Services.WorldCollision;

namespace CX.Alloy.Db;

public static unsafe partial class DbAnim
{
    internal static bool IntegratedTemporalCheck(ExtenderLog log)
    {
        var check=new Checker(log,"IntegratedTemporalCheck");
        DbId scene=SceneDb.Scenes.Alloc(),actor=default;
        int recipe=-1,range=-1,part=-1;
        try
        {
            SceneDb.SceneIsWorld[scene.Index]=true;SetSceneGate(scene,true);
            var model=StitchBody(true);model.Anims=Chain().Anims;
            // Three authored Bezier position keys: the distant third
            // key is outside the actual .1 -> .15 run interval.
            model.Anims[0].Nodes[0].Controllers=new[]
            {
                new CX.Alloy.Mdl.ControllerTrack { Type= CtlPosition,Columns=3,Bezier=true,
                    Times=new[]{0f,1f,2f},Values=new float[]{
                        0,0,0, 0,0,0, 0,0,0,
                        2,0,0, 0,0,0, 0,0,0,
                        100,0,0, 0,0,0, 0,0,0}},
                new CX.Alloy.Mdl.ControllerTrack { Type=CtlOrientation,Columns=4,
                    Times=new[]{0f},Values=new[]{0f,0f,0f,1f}},
                new CX.Alloy.Mdl.ControllerTrack { Type=CtlScale,Columns=1,
                    Times=new[]{0f},Values=new[]{1f}}
            };
            // Chain's inherited three-key linear mid track uses the
            // optional curve evaluator (enabled by default). This positive
            // fixture requires supported linear interpolation, while mid
            // must still lack orientation and scale declarations.
            model.Anims[0].Nodes[1].Controllers=new[]
            {
                new CX.Alloy.Mdl.ControllerTrack { Type=CtlPosition,Columns=3,
                    Times=new[]{0f,2f},Values=new[]{0f,0f,0f,4f,0f,0f}}
            };
            var mesh=model.Nodes[2].Mesh!;
            // Unique fixture geometry avoids other tests' content refs.
            mesh.Positions[2]=new Vector3(0,1.1234f,0);
            actor=Subject(model,scene,out int first);
            if(actor.IsNull)return false;
            int i=actor.Index;part=first+2;
            SceneDb.ObjKindOf[i]=ObjKind.Model;SceneDb.HitObjClass[i]=HitTest.ClassCharacter;
            SceneDb.ObjSeamFlags[i]=0;SceneDb.TextOffsetBehavior[i]=0;
            SceneDb.ObjFacade[i]=0;
            SceneDb.SetAttachTo(i,default);SceneDb.SetAttachPart(i,-1);
            for(int p=first;p<first+3;p++)
            {
                SceneDb.PartRecipe[p]=-1;SceneDb.PartMeshDef[p]=model.Nodes[p-first].Mesh;
                SceneDb.PartMtr[p]=null;
            }
            SceneDb.PartParent[part]=first;ScanTree(i);
            range=MeshArena.Acquire(mesh,model.Nodes[2].Skin);
            recipe=DrawRecipe.FlagsForCheck(RecipeFlag.Skinned);
            if(range<0||recipe<0)return false;
            DrawRecipe.RangeForCheck(recipe,range);DrawRecipe.Assign(part,recipe);
            if(PlayAnimationCore(actor,"wave",1f,RunFlags.NoFadeIn,.1f)==0)return false;
            // Real animation step, synthetic native input/walk evidence.
            var key=new CoordinatedKey(1,2,3,4,5);
            long frame=RenderSnapshot.FrameSeq;
            int thread=Environment.CurrentManagedThreadId;
            var review=new NativePoseTemporalReview();
            review.Begin(key,1,frame,thread,PoseTemporalClock.Next());
            review.Walk(key,1,frame,thread,PoseTemporalClock.Next(),Vector3.Zero,
                WalkBoundaryEvidence.NativeNoProgress,false);
            _frame++;AnimateOneExternal(actor,.05f);
            var pose=ReadTemporalPose(actor);
            var ordered=review.Associate(key,1,frame,thread,PoseTemporalClock.Next(),
                scene.Value,actor.Value,Vector3.Zero,pose);
            check.Expect(ordered==TemporalPoseResult.OrderedSample,$"actual animation step {ordered} writers={pose.Writers}");
            var resources=new List<ActorPoseReference.SkinIdentity>();
            var parts=ActorPoseReference.CaptureStable(scene,actor,out var gaps,evidence:resources);
            var result=IntegratedSkinTemporal.Review(ordered,pose,parts,resources,gaps);
            check.Expect(result==IntegratedSkinResult.StageSample,$"actual stage solve {result} parts={parts.Length} gaps={gaps}");
            if(resources.Count!=1)return false;
            var old=resources[0];
            int boundWork=0;
            bool haveHierarchy=TryExecutedAnimationHierarchy(actor,pose,ref boundWork,65536,out var hierarchy);
            check.Expect(haveHierarchy,$"actual executed hierarchy work={boundWork} curves={CX.Services.Anim.AnimKnobs.Curves.V}");
            if(!haveHierarchy)return false;
            check.Expect(hierarchy.Links.Length==3&&
                hierarchy.From==.1f&&hierarchy.To==.1f+.05f&&hierarchy.Links[0].Missing==0&&
                hierarchy.Links[0].Range.Translation>=2&&hierarchy.Links[0].Range.Translation<2.00001&&
                hierarchy.MissingChannels>0,$"actual interval excludes distant key: from={hierarchy.From:R} to={hierarchy.To:R} missing={hierarchy.MissingChannels} root_translation={hierarchy.Links[0].Range.Translation:R}");
            check.Expect(TryExecutedSkinRange(result,pose,parts,resources,ref boundWork,262144,out var local)&&
                local.Parts==1&&local.From==.1f&&local.To==.1f+.05f&&local.Radius>=2&&local.Radius<10,
                "actual local weighted bone-path interval");
            boundWork=0;
            check.Expect(!TryExecutedAnimationHierarchy(actor,pose with { RunGeneration=pose.RunGeneration+1 },
                ref boundWork,65536,out _),"wrong executed generation");
            boundWork=0;
            check.Expect(!TryExecutedSkinRange(IntegratedSkinResult.TemporalRefused,pose,parts,resources,
                ref boundWork,262144,out _),"unassociated interval refusal");
            // Mid is position-only; a demanded path through it cannot
            // turn its sampled orientation and scale into declarations.
            var midId=SceneDb.Parts.IdAt(first+1);
            if(hierarchy.Links.Length!=3)return false;
            var missingPath=new[]{hierarchy.Links[1],hierarchy.Links[0]};
            boundWork=0;
            check.Expect(!PosedIntervalReference.PathRadius(1,missingPath,midId.Value,actor.Value,
                ref boundWork,65536,out _),"missing required path channel refusal");
            AlloyRenderer.DbBonePublish();
            resources.Clear();
            parts=ActorPoseReference.CaptureStable(scene,actor,out gaps,evidence:resources);
            result=IntegratedSkinTemporal.Review(ordered,pose,parts,resources,gaps);
            check.Expect(result==IntegratedSkinResult.CpuPublishedSample,$"actual CPU publication {result}");
            check.Expect(IntegratedSkinTemporal.Review(ordered,pose,parts,new[]{old},gaps)==
                IntegratedSkinResult.StaleResource,"pre-publication evidence refused");
            if(resources.Count!=1)return false;
            var published=resources[0];
            check.Expect(IntegratedSkinTemporal.Review(TemporalPoseResult.MissingWalk,pose,parts,resources,gaps)==
                IntegratedSkinResult.TemporalRefused,"missing native movement association");

            // Actual recipe quarantine and arena free-list reallocation.
            DrawRecipe.Assign(part,-1);DrawRecipe.RangeForCheck(recipe,-1);
            DrawRecipe.ReleaseForCheck(recipe);recipe=-1;
            MeshArena.Release(range);range=-1;
            MeshArena.FrameEdgeForCheck();DrawRecipe.Pump();DrawRecipe.Pump();
            check.Expect(!MeshArena.HostRangeMatches(published.Range,published.RangeGeneration),"retired arena generation");
            range=MeshArena.Acquire(mesh,model.Nodes[2].Skin);
            recipe=DrawRecipe.FlagsForCheck(RecipeFlag.Skinned);
            if(range<0||recipe<0)return false;
            DrawRecipe.RangeForCheck(recipe,range);DrawRecipe.Assign(part,recipe);
            check.Expect(range==published.Range&&!MeshArena.HostRangeMatches(range,published.RangeGeneration),
                $"actual arena recycle old={published.Range} new={range}");
            check.Expect(recipe==published.Recipe&&DrawRecipe.Gen(recipe)!=published.RecipeGeneration,
                $"actual recipe recycle old={published.Recipe} new={recipe}");
            check.Expect(IntegratedSkinTemporal.Review(ordered,pose,parts,resources,gaps)==
                IntegratedSkinResult.StaleResource,"recycled resource evidence refused");
            boundWork=0;
            check.Expect(!TryExecutedSkinRange(IntegratedSkinResult.CpuPublishedSample,pose,parts,resources,
                ref boundWork,262144,out _),"recycled geometry range refusal");
            PlayAnimationCore(actor,"wave",1f,RunFlags.NoFadeIn,0);
            boundWork=0;
            check.Expect(!TryExecutedAnimationHierarchy(actor,pose,ref boundWork,65536,out _),
                "replayed run interval refusal");
            if(check.Ok)log.Info("EFP_EXECUTED_ANIMATION_RANGE_SCENE_SELFCHECK_PASS (actual binding and interval, local weighted path, missing channel and recycled resource refusal)");
            check.Expect(IntegratedSkinTemporal.Review(ordered,pose,parts,resources,gaps)==
                IntegratedSkinResult.TemporalRefused,"same-animation restart invalidates integration");
            if(check.Ok)log.Info("EFP_INTEGRATED_TEMPORAL_SCENE_SELFCHECK_PASS (actual step, stage and CPU publication, real arena and recipe reuse, synthetic walk, no authorization)");
            return check.Ok;
        }
        finally
        {
            if(part>=0&&SceneDb.Parts.LiveAt(part))DrawRecipe.Assign(part,-1);
            if(recipe>=0){DrawRecipe.RangeForCheck(recipe,-1);DrawRecipe.ReleaseForCheck(recipe);}
            if(range>=0)MeshArena.Release(range);
            if(SceneDb.Objects.Valid(actor))Drop(actor);
            if(SceneDb.Scenes.Valid(scene))SceneDb.Scenes.Free(scene);
        }
    }
}
#endif
