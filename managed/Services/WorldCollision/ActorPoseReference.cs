#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Numerics;
using CX.Alloy;
using CX.Alloy.Db;
using CX.Alloy.Mdl;

namespace CX.Services.WorldCollision;

// Cold sampled pose reader. Does not compose, move, hide, or animate anything.
// Direct actor meshes and known attachment chains are distinct observations;
// attachment role does not imply a weapon, shield or physical obstacle.
internal static class ActorPoseReference
{
    internal readonly record struct SkinIdentity(uint Part,int Recipe,uint RecipeGeneration,int Range,int RangeGeneration,int BoneBase,DbBoneEvidence Palette);
    private static (long,long,long,long,long,int,long) Stamp()=>(
        SceneDb.Objects.MarkClock,SceneDb.Parts.MarkClock,SceneDb.Scenes.MarkClock,
        SceneDb.Cameras.MarkClock,SceneDb.Tiles.MarkClock,DrawRecipe.ContentSerial,RenderSnapshot.FrameSeq);

    // Synchronous sampled observation, not a reusable lease. Caller must
    // run on the owning game thread. Marked and observed value changes
    // refuse; unobserved mutations/ABA and identical bounds remain gaps.
    internal static ActorPartEnvelope[] CaptureStable(DbId scene,DbId actor,out GeometryGap gaps,
        Action? between=null,List<SkinIdentity>? evidence=null)
    {
        var stamp=Stamp();
        var firstIds=new List<SkinIdentity>();
        var firstAttachments=new List<ActorAttachmentEvidence>();
        var first=Capture(scene,actor,out gaps,firstIds,firstAttachments);
        between?.Invoke(); // fixture seam; production caller leaves null
        var secondIds=new List<SkinIdentity>();
        var secondAttachments=new List<ActorAttachmentEvidence>();
        var second=Capture(scene,actor,out var other,secondIds,secondAttachments);
        if(stamp!=Stamp()||gaps!=other||!first.AsSpan().SequenceEqual(second)||
            !System.Linq.Enumerable.SequenceEqual(firstIds,secondIds)||
            !System.Linq.Enumerable.SequenceEqual(firstAttachments,secondAttachments))
        {gaps|=other|GeometryGap.Dynamic|GeometryGap.Transform;return Array.Empty<ActorPartEnvelope>();}
        evidence?.AddRange(firstIds);
        return first;
    }

    internal static ActorPartEnvelope[] Capture(DbId scene,DbId actor,out GeometryGap gaps,
        List<SkinIdentity>? identities=null,List<ActorAttachmentEvidence>? attachments=null)
    {
        gaps=GeometryGap.SceneInventory|GeometryGap.Dynamic|GeometryGap.Material;
        var result=new List<ActorPartEnvelope>();
        if(!SceneDb.Scenes.Valid(scene)||!SceneDb.SceneIsWorld[scene.Index]||
            !SceneDb.Objects.Valid(actor)||SceneDb.ObjScene[actor.Index]!=scene||
            !CameraObstacleEvidence.CharacterOwned(scene,actor.Index,out _))
        {gaps|=GeometryGap.Malformed;return result.ToArray();}
        int work=0;
        Span<Matrix4x4> palette=stackalloc Matrix4x4[64];
        for(int o=1;o<SceneDb.Objects.High;o++)
        {
            if(!SceneDb.Objects.LiveAt(o)||SceneDb.ObjScene[o]!=scene||SceneDb.ObjKindOf[o]!=ObjKind.Model)continue;
            DbId owner=SceneDb.Objects.IdAt(o);
            bool belongs=owner==actor;
            if(!belongs)
            {
                DbId cursor=owner;
                for(int depth=0;depth<64;depth++)
                {
                    DbId parent=SceneDb.ObjAttachTo[cursor.Index];
                    if(parent.IsNull)break;
                    if(!SceneDb.Objects.Valid(parent)||SceneDb.ObjScene[parent.Index]!=scene)
                    {gaps|=GeometryGap.SceneInventory;break;}
                    if(parent==actor){belongs=true;break;}
                    cursor=parent;
                }
                if(!belongs)
                {
                    if(DbAnim.GraftRoot(o)==actor.Index)gaps|=GeometryGap.Dynamic|GeometryGap.DrawBounds;
                    continue;
                }
            }
            if(attachments!=null)attachments.Add(ActorAttachmentPolicy.Observe(scene,actor,owner));
            int first=SceneDb.ObjPartFirst[o],count=SceneDb.ObjPartCount[o];
            if(first<0||count<0||(long)first+count>SceneDb.Parts.High)
            {gaps|=GeometryGap.Malformed;continue;}
            for(int p=first;p<first+count;p++)
            {
                if(!SceneDb.Parts.LiveAt(p)||SceneDb.PartObj[p]!=owner)
                {gaps|=GeometryGap.Malformed;continue;}
                if(SceneDb.PartMerged[p])continue;
                bool enabled=true;
                for(int parent=p;parent!=-1;parent=SceneDb.PartParent[parent])
                {
                    if(parent<first||parent>p||!SceneDb.Parts.LiveAt(parent)||
                        SceneDb.PartObj[parent]!=owner||SceneDb.PartParent[parent]>=parent)
                    {gaps|=GeometryGap.Malformed;enabled=false;break;}
                    if(!SceneDb.PartEnabled[parent]){gaps|=GeometryGap.DrawBounds;enabled=false;break;}
                }
                if(!enabled)continue;
                var model=SceneDb.PartModel[p];int n=SceneDb.PartNode[p];
                if(model==null||(uint)n>=(uint)model.Nodes.Length)
                {gaps|=GeometryGap.Malformed;continue;}
                if(model.Refusals!=0)gaps|=GeometryGap.Malformed;
                var node=model.Nodes[n];var mesh=SceneDb.PartMeshDef[p];
                if(node.Kind==NodeKind.Skin)
                {
                    if(result.Count>=ActorClearanceReference.MaxParts)
                    {gaps|=GeometryGap.Budget;return result.ToArray();}
                    int recipe=SceneDb.PartRecipe[p],at=SceneDb.PartBoneBase[p];
                    uint gen=DrawRecipe.Gen(recipe);
                    var mtr=SceneDb.PartMtr[p];
                    var partId=SceneDb.Parts.IdAt(p);
                    if(!DrawRecipe.Held(recipe)||(DrawRecipe.Flags(recipe)&RecipeFlag.Skinned)==0||
                        !AlloyRenderer.TryDbBoneEvidence(at,partId.Value,out var paletteEvidence)||
                        (mtr!=null&&(mtr.ShaderVs.Length!=0||mtr.ShaderFs.Length!=0||mtr.ShaderGs.Length!=0))||
                        !AlloyRenderer.CopyDbSkinPalette(at,palette))
                    {gaps|=GeometryGap.DrawBounds;continue;}
                    int range=DrawRecipe.Range(recipe);
                    if(!MeshArena.HostPosedSkinBounds(range,palette,SceneDb.PartWorld[p],ref work,262144,
                        out var skinLo,out var skinHi,out int rangeGen))
                    {gaps|=work>=262144?GeometryGap.Budget:GeometryGap.DrawBounds;continue;}
                    if(!ActorClearanceReference.Envelope(owner.Value,SceneDb.Parts.IdAt(p).Value,
                        owner==actor?ActorPartRole.Body:ActorPartRole.Attachment,skinLo,skinHi,out var skinEnvelope))
                    {gaps|=GeometryGap.Malformed;continue;}
                    if(!DrawRecipe.Held(recipe)||DrawRecipe.Gen(recipe)!=gen||
                        SceneDb.PartRecipe[p]!=recipe||SceneDb.PartBoneBase[p]!=at||DrawRecipe.Range(recipe)!=range||
                        !SceneDb.Parts.Valid(partId)||!MeshArena.HostRangeMatches(range,rangeGen)||
                        !AlloyRenderer.DbBoneEvidenceMatches(at,paletteEvidence,palette))
                    {gaps|=GeometryGap.Transform;continue;}
                    identities?.Add(new(partId.Value,recipe,gen,range,rangeGen,at,paletteEvidence));
                    result.Add(skinEnvelope);continue;
                }
                if(mesh==null)
                {
                    if(node.Mesh is { Render:true,WalkMesh:false,Indices.Length:>0 })gaps|=GeometryGap.DrawBounds;
                    continue;
                }
                if(!mesh.Render||mesh.WalkMesh)continue;
                if(node.Kind!=NodeKind.TriMesh||node.Skin!=null||SceneDb.PartBoneBase[p]>=0)
                {gaps|=GeometryGap.Dynamic|GeometryGap.DrawBounds;continue;}
                if(mesh.Indices.Length==0||mesh.Indices.Length%3!=0)
                {gaps|=GeometryGap.Malformed;continue;}
                var m=SceneDb.PartWorld[p];
                if(m.M14!=0||m.M24!=0||m.M34!=0||m.M44!=1)
                {gaps|=GeometryGap.Transform;continue;}
                Vector3 lo=new(float.MaxValue),hi=new(float.MinValue);bool valid=true;
                foreach(uint index in mesh.Indices)
                {
                    if(++work>262144){gaps|=GeometryGap.Budget;return result.ToArray();}
                    if(index>=mesh.Positions.Length){gaps|=GeometryGap.Malformed;valid=false;break;}
                    Vector3 v=Vector3.Transform(mesh.Positions[index],m);
                    if(!FiniteWallFace.Finite(v)){gaps|=GeometryGap.Transform;valid=false;break;}
                    lo=Vector3.Min(lo,v);hi=Vector3.Max(hi,v);
                }
                if(!valid)continue;
                if(result.Count>=ActorClearanceReference.MaxParts){gaps|=GeometryGap.Budget;return result.ToArray();}
                if(!ActorClearanceReference.Envelope(owner.Value,SceneDb.Parts.IdAt(p).Value,
                    owner==actor?ActorPartRole.Body:ActorPartRole.Attachment,lo,hi,out var envelope))
                {gaps|=GeometryGap.Malformed;continue;}
                result.Add(envelope);
            }
        }
        if(result.Count==0)gaps|=GeometryGap.DrawBounds;
        return result.ToArray();
    }
}
#endif
