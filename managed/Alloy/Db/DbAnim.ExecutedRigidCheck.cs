#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;
using CX.Alloy.Mdl;
using CX.Framework;
using CX.Services.WorldCollision;

namespace CX.Alloy.Db;

public static unsafe partial class DbAnim
{
    internal static bool ExecutedRigidCheck(ExtenderLog log)
    {
        var check=new Checker(log,"ExecutedRigidCheck");
        DbId scene=SceneDb.Scenes.Alloc(),actor=default,item=default;
        int ar=-1,ir=-1,ap=-1,ip=-1,recipeA=-1,recipeI=-1;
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
                for(int p=f;p<f+3;p++){SceneDb.PartRecipe[p]=-1;SceneDb.PartMtr[p]=null;}
                ScanTree(o);
            }
            ap=af+2;ip=inf+2;
            ar=MeshArena.Acquire(body.Nodes[2].Mesh!);ir=MeshArena.Acquire(equipment.Nodes[2].Mesh!);
            recipeA=DrawRecipe.FlagsForCheck(RecipeFlag.None);recipeI=DrawRecipe.FlagsForCheck(RecipeFlag.None);
            if(ar<0||ir<0||recipeA<0||recipeI<0)return false;
            DrawRecipe.RangeForCheck(recipeA,ar);DrawRecipe.RangeForCheck(recipeI,ir);
            DrawRecipe.Assign(ap,recipeA);DrawRecipe.Assign(ip,recipeI);
            SceneDb.SetAttachTo(item.Index,actor);SceneDb.SetAttachPart(item.Index,af);
            SceneDb.ObjScale[item.Index]=2;SetVisualScale(actor,3,0);
            Moved(actor.Index);ComposeObject(actor);Moved(item.Index);ComposeObject(item);
            if(PlayAnimationCore(actor,"wave",1,RunFlags.NoFadeIn,.1f)==0)return false;
            var key=new CoordinatedKey(1,2,3,4,5);long frame=RenderSnapshot.FrameSeq;
            int thread=Environment.CurrentManagedThreadId;
            var review=new NativePoseTemporalReview();
            review.Begin(key,1,frame,thread,PoseTemporalClock.Next());
            review.Walk(key,1,frame,thread,PoseTemporalClock.Next(),Vector3.Zero,WalkBoundaryEvidence.NativeNoProgress,false);
            _frame++;AnimateOneExternal(actor,.05f);
            var pose=ReadTemporalPose(actor);
            var association=review.Associate(key,1,frame,thread,PoseTemporalClock.Next(),scene.Value,actor.Value,Vector3.Zero,pose);
            int work=0;
            bool direct=TryExecutedRigidRange(association,pose,SceneDb.Parts.IdAt(ap),ref work,65536,out var a);
            check.Expect(direct&&a.Radius>=2+2*a.Mesh.Radius,$"direct rigid executed range {direct} {a.Radius:R} {association}");
            work=0;var id=SceneDb.Parts.IdAt(ip);
            bool attached=TryExecutedRigidRange(association,pose,id,ref work,65536,out var b);
            check.Expect(attached&&b.Radius>=2+6*b.Mesh.Radius&&b.Radius<2+6*b.Mesh.Radius+.0001,
                $"independent scale resets animated anchor gain {attached} radius={b.Radius:R} mesh={b.Mesh.Radius:R}");
            PoseWritten(item);work=0;
            check.Expect(!TryExecutedRigidRange(association,pose,id,ref work,65536,out _),"same-value external pose writer refusal");
            SceneDb.SetAttachPart(item.Index,af);work=0;
            check.Expect(!TryExecutedRigidRange(association,pose,id,ref work,65536,out _),"same-anchor mutation refusal");
            if(check.Ok)log.Info("EFP_EXECUTED_RIGID_RANGE_SCENE_SELFCHECK_PASS (actual step and compose, rigid arena, independent rider gain, writer and anchor refusal)");
            return check.Ok;
        }
        finally
        {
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
