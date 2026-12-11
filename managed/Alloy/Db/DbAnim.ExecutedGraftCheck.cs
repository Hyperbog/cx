#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;
using CX.Alloy.Mdl;
using CX.Framework;
using CX.Services.WorldCollision;

namespace CX.Alloy.Db;

public static unsafe partial class DbAnim
{
    internal static bool ExecutedGraftCheck(ExtenderLog log)
    {
        var check=new Checker(log,"ExecutedGraftCheck");
        DbId scene=SceneDb.Scenes.Alloc(),actor=default,piece=default;
        int[] ps={-1,-1,-1},ranges={-1,-1,-1},recipes={-1,-1,-1};
        try
        {
            SceneDb.SceneIsWorld[scene.Index]=true;SetSceneGate(scene,true);
            var body=StitchBody(true);var graft=StitchPiece(1);
            body.Nodes[2].Kind=NodeKind.TriMesh;body.Nodes[2].Skin=null;
            graft.Nodes[2].Kind=NodeKind.TriMesh;graft.Nodes[2].Skin=null;
            body.Nodes[2].Mesh!.Positions[2]=new(0,1.4567f,0);
            graft.Nodes[2].Mesh!.Positions[2]=new(0,-1.5678f,0);
            graft.Nodes[1].Mesh!.Positions[2]=new(0,-1.6789f,0);
            ControllerTrack[] Tracks(float x,float scale)=>new[]{
                new ControllerTrack{Type=CtlPosition,Columns=3,Times=new[]{0f,1f},Values=new[]{0f,0f,0f,x,0f,0f}},
                new ControllerTrack{Type=CtlOrientation,Columns=4,Times=new[]{0f},Values=new[]{0f,0f,0f,1f}},
                new ControllerTrack{Type=CtlScale,Columns=1,Times=new[]{0f},Values=new[]{scale}}};
            body.Anims=Chain().Anims;
            body.Anims[0].Nodes=new[]{
                new AnimNode{Name="root",Parent=-1,Controllers=Tracks(2,1)},
                new AnimNode{Name="mid",Parent=0,Controllers=Tracks(4,2)},
                new AnimNode{Name="askin",Parent=0,Controllers=Tracks(0,1)},
                new AnimNode{Name="groot",Parent=1,Controllers=Tracks(6,1)},
                new AnimNode{Name="glone",Parent=3,Controllers=Tracks(0,1)},
                new AnimNode{Name="gskin",Parent=3,Controllers=Tracks(1,1)}};
            actor=Subject(body,scene,out int af);piece=Subject(graft,scene,out int pf);
            if(actor.IsNull||piece.IsNull)return false;
            foreach(var obj in new[]{actor,piece})
            {
                int o=obj.Index,f=SceneDb.ObjPartFirst[o];
                SceneDb.ObjKindOf[o]=ObjKind.Model;SceneDb.HitObjClass[o]=obj==actor?HitTest.ClassCharacter:(byte)0;
                SceneDb.ObjSeamFlags[o]=0;SceneDb.TextOffsetBehavior[o]=0;SceneDb.ObjFacade[o]=0;
                SceneDb.SetAttachTo(o,default);SceneDb.SetAttachPart(o,-1);
                SceneDb.PartParent[f+2]=f;
                for(int p=f;p<f+3;p++)
                {
                    SceneDb.PartRecipe[p]=-1;SceneDb.PartMtr[p]=null;
                    SceneDb.PartMeshDef[p]=SceneDb.PartModel[p]!.Nodes[SceneDb.PartNode[p]].Mesh;
                }
                ScanTree(o);
            }
            ps[0]=af+2;ps[1]=pf+1;ps[2]=pf+2;
            for(int i=0;i<3;i++)
            {
                ranges[i]=MeshArena.Acquire(ModelMesh(ps[i])!,ModelSkin(ps[i]));
                recipes[i]=DrawRecipe.FlagsForCheck(i==1?RecipeFlag.Skinned:RecipeFlag.None);
                if(ranges[i]<0||recipes[i]<0)return false;
                DrawRecipe.RangeForCheck(recipes[i],ranges[i]);DrawRecipe.Assign(ps[i],recipes[i]);
            }
            SceneDb.ObjSeamFlags[piece.Index]|=(uint)SeamFlag.Composed;
            if(!SceneDb.PieceLink(actor,piece))return false;
            SceneDb.SetAttachTo(piece.Index,actor);SceneDb.SetAttachPart(piece.Index,af+1);
            SceneDb.ObjScale[piece.Index]=2;
            Moved(actor.Index);ComposeObject(actor);Moved(piece.Index);ComposeObject(piece);
            SkinObject(piece);
            if(PlayAnimationCore(actor,"wave",1,RunFlags.NoFadeIn,.1f)==0||
                !ArmPoseEndpoints(scene,actor))return false;
            var key=new CoordinatedKey(1,2,3,4,5);long frame=RenderSnapshot.FrameSeq;
            int thread=Environment.CurrentManagedThreadId;var review=new NativePoseTemporalReview();
            review.Begin(key,1,frame,thread,PoseTemporalClock.Next());
            review.Walk(key,1,frame,thread,PoseTemporalClock.Next(),Vector3.Zero,WalkBoundaryEvidence.NativeNoProgress,false);
            _frame++;AnimateOneExternal(actor,.05f);
            var pose=ReadTemporalPose(actor);
            var association=review.Associate(key,1,frame,thread,PoseTemporalClock.Next(),scene.Value,actor.Value,Vector3.Zero,pose);
            var status=ReviewPoseEndpoints(association,pose,out var endpoints,forward:true);
            check.Expect(status==PoseEndpointResult.ObservedEndpoints&&endpoints.Parts==3,
                $"graft endpoints {status} parts={endpoints.Parts} association={association}");
            check.Expect(SceneDb.PartPos[pf].X>.8f&&SceneDb.PartPos[pf].X<1f,
                $"actual anchor-scoped graft key {SceneDb.PartPos[pf]}");
            check.Expect(endpoints.Forward.RigidParts==1&&endpoints.Forward.GraftRigidParts==1&&
                endpoints.Forward.GraftSkinParts==1&&endpoints.Forward.CrossInfluences==1&&endpoints.Forward.GraftIdealRadius>0,
                $"actual graft and cross owner range {endpoints.Forward}");
            SceneDb.SetAttachPart(piece.Index,af+1);
            check.Expect(ReviewPoseEndpoints(association,pose,out _,forward:true)!=PoseEndpointResult.ObservedEndpoints,
                "same anchor write refuses old graft interval");
            if(check.Ok)log.Info("EFP_EXECUTED_GRAFT_INTERVAL_SCENE_SELFCHECK_PASS (actual scoped binding and graft palette producer, direct graft rigid and cross-owner skin, ideal range only)");
            return check.Ok;
        }
        finally
        {
            ResetPoseEndpoints();
            for(int i=0;i<3;i++)
            {
                if(ps[i]>=0&&SceneDb.Parts.LiveAt(ps[i]))DrawRecipe.Assign(ps[i],-1);
                if(recipes[i]>=0){DrawRecipe.RangeForCheck(recipes[i],-1);DrawRecipe.ReleaseForCheck(recipes[i]);}
                if(ranges[i]>=0)MeshArena.Release(ranges[i]);
            }
            if(SceneDb.Objects.Valid(actor))SceneDb.PieceDropAll(actor);
            if(SceneDb.Objects.Valid(piece))
            {SceneDb.ObjSeamFlags[piece.Index]&=~(uint)SeamFlag.Composed;SceneDb.SetAttachTo(piece.Index,default);Drop(piece);}
            if(SceneDb.Objects.Valid(actor))Drop(actor);
            if(SceneDb.Scenes.Valid(scene))SceneDb.Scenes.Free(scene);
        }
    }
}
#endif
