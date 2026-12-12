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

    // Cold opt-in sample of effective arena bounds, independently of the
    // existing spheres. Refused shapes remain in the list with no box.
    private const int CompoundBudget=1048576;
    internal static ActorCompoundSample? CaptureCompound(DbId scene,DbId actor,
        ActorPartEnvelope[] expected,IReadOnlyList<SkinIdentity> resources,GeometryGap gaps)
    {
        if(!SceneDb.Scenes.Valid(scene)||!SceneDb.Objects.Valid(actor)||
            SceneDb.ObjScene[actor.Index]!=scene||expected.Length>ActorClearanceReference.MaxParts)return null;
        var stamp=Stamp();long attach=DbAnim.AttachmentRevision;
        var origin=SceneDb.ObjWorld[actor.Index].Translation;
        var skins=new Dictionary<uint,SkinIdentity>();
        foreach(var s in resources)if(!skins.TryAdd(s.Part,s))return null;
        var rows=new ActorCompoundPart[expected.Length];int work=0;
        Span<Matrix4x4> palette=stackalloc Matrix4x4[64];
        for(int i=0;i<expected.Length;i++)
        {
            var e=expected[i];var id=new DbId(e.Part);var owner=new DbId(e.Object);
            if(!SceneDb.Parts.Valid(id)||!SceneDb.Objects.Valid(owner)||
                SceneDb.ObjScene[owner.Index]!=scene||SceneDb.PartObj[id.Index]!=owner)return null;
            int p=id.Index,n=SceneDb.PartNode[p];var model=SceneDb.PartModel[p];
            if(model==null||(uint)n>=(uint)model.Nodes.Length)return null;
            var node=model.Nodes[n];bool skin=node.Kind==NodeKind.Skin;
            var topology=ActorAttachmentPolicy.Observe(scene,actor,owner);
            var world=SceneDb.PartWorld[p];int recipe=SceneDb.PartRecipe[p];
            var row=new ActorCompoundPart(e.Object,e.Part,topology.Kind,topology.Parent.Value,
                topology.Anchor.Value,model.Name,node.Name,topology.AnchorName,skin,world,
                recipe,0,-1,0,default,GeometryGap.DrawBounds);
            rows[i]=row;
            if(!DrawRecipe.Held(recipe)||model.Refusals!=0)continue;
            uint gen=DrawRecipe.Gen(recipe);int range=DrawRecipe.Range(recipe);
            row=row with { RecipeGeneration=gen,Range=range };rows[i]=row;
            var flags=DrawRecipe.Flags(recipe);var mtr=SceneDb.PartMtr[p];
            if((flags&(RecipeFlag.Dangly|RecipeFlag.AnimMesh|RecipeFlag.Wash|RecipeFlag.Beaming))!=0||
                ((flags&RecipeFlag.Skinned)!=0)!=skin||
                (mtr!=null&&(mtr.ShaderVs.Length!=0||mtr.ShaderFs.Length!=0||mtr.ShaderGs.Length!=0))||
                (!skin&&(node.Kind!=NodeKind.TriMesh||SceneDb.PartBoneBase[p]>=0||
                    !ReferenceEquals(DrawRecipe.Mesh(recipe),SceneDb.PartMeshDef[p]))))continue;
            SkinIdentity sid=default;
            if(skin&&(!skins.TryGetValue(e.Part,out sid)||sid.Recipe!=recipe||sid.RecipeGeneration!=gen||
                sid.Range!=range||sid.BoneBase!=SceneDb.PartBoneBase[p]||
                !AlloyRenderer.CopyDbSkinPalette(sid.BoneBase,palette)||
                !AlloyRenderer.DbBoneEvidenceMatches(sid.BoneBase,sid.Palette,palette)))continue;
            if(!MeshArena.HostNumericBounds(range,skin,palette,world,origin,ref work,CompoundBudget,
                out _,out int rg,out var lo,out var hi))
            {
                if(work>=CompoundBudget)rows[i]=row with { Gaps=row.Gaps|GeometryGap.Budget };
                continue;
            }
            var box=new SampleBodyBox(lo,hi,true);
            if(!box.Supported||!SceneDb.Parts.Valid(id)||!SceneDb.Objects.Valid(owner)||
                SceneDb.PartObj[p]!=owner||SceneDb.PartWorld[p]!=world||
                SceneDb.PartRecipe[p]!=recipe||!DrawRecipe.Held(recipe)||DrawRecipe.Gen(recipe)!=gen||
                DrawRecipe.Range(recipe)!=range||!MeshArena.HostRangeMatches(range,rg)||
                topology!=ActorAttachmentPolicy.Observe(scene,actor,owner)||
                (skin&&(rg!=sid.RangeGeneration||SceneDb.PartBoneBase[p]!=sid.BoneBase||
                    !AlloyRenderer.DbBoneEvidenceMatches(sid.BoneBase,sid.Palette,palette))))return null;
            rows[i]=row with { Bounds=box,RangeGeneration=rg,Gaps=GeometryGap.None };
        }
        if(stamp!=Stamp()||attach!=DbAnim.AttachmentRevision||
            !SceneDb.Objects.Valid(actor)||SceneDb.ObjWorld[actor.Index].Translation!=origin)return null;
        return ActorCompoundSample.Create(actor.Value,origin,expected,rows,work,gaps);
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
