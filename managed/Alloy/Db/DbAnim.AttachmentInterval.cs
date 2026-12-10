#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using CX.Alloy.Mdl;
using CX.Services.WorldCollision;

namespace CX.Alloy.Db;

internal readonly record struct DeclaredAttachmentRange(uint Owner,uint Parent,uint Anchor,
    byte Mode,bool Graft,double Gain);
internal readonly record struct RigidRangeObservation(uint Part,int Recipe,uint RecipeGeneration,
    int Range,int RangeGeneration,double Radius);

public static unsafe partial class DbAnim
{
    // Sampled effective geometry only; no lease, shader or morph proof.
    internal static bool TryRigidLocalRadius(DbId id,ref int work,int budget,out RigidRangeObservation result)
    {
        result=default;
        if(!SceneDb.Parts.Valid(id))return false;
        int p=id.Index,recipe=SceneDb.PartRecipe[p],node=SceneDb.PartNode[p];
        var model=SceneDb.PartModel[p];var mtr=SceneDb.PartMtr[p];
        if(model==null||model.Refusals!=0||(uint)node>=(uint)model.Nodes.Length||
            model.Nodes[node].Kind!=NodeKind.TriMesh||model.Nodes[node].Skin!=null||
            !SceneDb.PartEnabled[p]||SceneDb.PartMerged[p]||SceneDb.PartBoneBase[p]>=0||
            !DrawRecipe.Held(recipe)||(DrawRecipe.Flags(recipe)&
            (RecipeFlag.Skinned|RecipeFlag.Dangly|RecipeFlag.AnimMesh|RecipeFlag.Wash|RecipeFlag.Beaming))!=0||
            (mtr!=null&&(mtr.ShaderVs.Length!=0||mtr.ShaderFs.Length!=0||mtr.ShaderGs.Length!=0)))return false;
        int range=DrawRecipe.Range(recipe);uint gen=DrawRecipe.Gen(recipe);
        if(!MeshArena.HostRigidRadius(range,ref work,budget,out double r,out int rg)||
            !SceneDb.Parts.Valid(id)||SceneDb.PartRecipe[p]!=recipe||!DrawRecipe.Held(recipe)||
            DrawRecipe.Gen(recipe)!=gen||DrawRecipe.Range(recipe)!=range||
            !MeshArena.HostRangeMatches(range,rg))return false;
        result=new(id.Value,recipe,gen,range,rg,r);return true;
    }

    // Root-to-leaf bounds about the moving actor origin in world axes
    // (rootGain=1 and no cross edges gives a purely actor-local reference).
    // Attachment declarations are external mathematical premises, not
    // derived from sampled matrices or visual callback observations.
    internal static bool TryDeclaredAnchorRadius(DbId actor,CommonAnchorObservation anchor,double initial,
        double rootGain,IReadOnlyDictionary<uint,PoseRangeLink> locals,
        IReadOnlyDictionary<uint,DeclaredAttachmentRange> attachments,ref int work,int budget,out double radius)
    {
        radius=0;
        if(actor.IsNull||anchor.Actor!=actor.Value||anchor.Part==0||
            anchor.Links==null||anchor.Links.Length==0||anchor.Links.Length>256||
            !AnimationTrackRange.Compose(new(0,1),new(0,rootGain),out var bound))return false;
        uint owner=actor.Value,part=0;
        var seenParts=new HashSet<uint>();var seenOwners=new HashSet<uint>{owner};
        for(int i=anchor.Links.Length-1;i>=0;i--)
        {
            if(work>=budget)return false;work++;
            var l=anchor.Links[i];
            if(l.Kind==CommonAnchorLinkKind.LocalPart)
            {
                if(l.Owner!=owner||l.Parent!=part||l.Part==0||!seenParts.Add(l.Part)||
                    !locals.TryGetValue(l.Part,out var v)||v.Part!=l.Part||v.Owner!=owner||
                    v.Parent!=part||v.Missing!=0||
                    !AnimationTrackRange.Compose(bound,v.Range,out bound))return false;
                part=l.Part;
            }
            else
            {
                bool graft=l.Kind==CommonAnchorLinkKind.GraftedPiece;
                if((!graft&&l.Kind!=CommonAnchorLinkKind.IndependentRider)||part==0||
                    l.Anchor!=part||l.Owner==0||!seenOwners.Add(l.Owner)||l.Mode!=0||
                    !attachments.TryGetValue(l.Owner,out var a)||a.Owner!=l.Owner||
                    a.Parent!=l.Parent||a.Anchor!=part||a.Mode!=l.Mode||a.Graft!=graft||
                    !PosedIntervalReference.AttachmentRange(bound,graft,a.Gain,out bound))return false;
                owner=l.Owner;part=0;
            }
        }
        return part==anchor.Part&&AnimationTrackRange.Radius(bound,initial,out radius);
    }

    internal static bool TryDeclaredCrossInfluence(DbId actor,SkinInfluenceChain influence,
        CommonAnchorObservation anchor,double rootGain,IReadOnlyDictionary<uint,PoseRangeLink> locals,
        IReadOnlyDictionary<uint,DeclaredAttachmentRange> attachments,ref int work,int budget,out double radius)
    {
        radius=0;
        if(influence.Parts==null||influence.Parts.Length==0||anchor.Links==null||
            influence.Parts.Length>anchor.Links.Length||anchor.Part!=influence.Parts[0])return false;
        for(int i=0;i<influence.Parts.Length;i++)
        {
            if(work>=budget)return false;work++;
            var l=anchor.Links[i];
            if(l.Kind!=CommonAnchorLinkKind.LocalPart||l.Owner!=influence.Owner||
                l.Part!=influence.Parts[i]||l.Parent!=(i+1<influence.Parts.Length?influence.Parts[i+1]:0u))return false;
        }
        return TryDeclaredAnchorRadius(actor,anchor,influence.BindRadius,rootGain,locals,attachments,
            ref work,budget,out radius);
    }
}
#endif
