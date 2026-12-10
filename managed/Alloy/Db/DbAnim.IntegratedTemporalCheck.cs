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
            PlayAnimationCore(actor,"wave",1f,RunFlags.NoFadeIn,0);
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
