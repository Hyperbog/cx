#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;
using CX.Alloy.Mdl;

namespace CX.Alloy.Db;

internal readonly record struct SkinInfluenceChain(int Slot,uint Owner,uint[] Parts,Matrix4x4 Bind,double BindRadius);
internal readonly record struct SkinChainObservation(SkinInfluenceChain[] Chains,bool Stitched,bool Published,int RangeGeneration,double WeightUpper,DbBoneEvidence Palette);

// Cold sampled provenance, not a lease or continuous collision certificate.
// Never rebuild a bind, compose an object, allocate a palette or publish one.
public static unsafe partial class DbAnim
{
    internal static bool TrySkinInfluenceChains(DbId id,ref int work,int budget,out SkinChainObservation result)
    {
        result=default;
        if(!SceneDb.Parts.Valid(id))return false;
        int p=id.Index,at=SceneDb.PartBoneBase[p],recipe=SceneDb.PartRecipe[p];
        var model=SceneDb.PartModel[p];int node=SceneDb.PartNode[p];
        var own=SceneDb.PartObj[p];
        if(model==null||model.Refusals!=0||(uint)node>=(uint)model.Nodes.Length||
            !SceneDb.Objects.Valid(own)||!SceneDb.PartEnabled[p]||SceneDb.PartMerged[p]||
            !DrawRecipe.Held(recipe)||(DrawRecipe.Flags(recipe)&RecipeFlag.Skinned)==0)return false;
        var stitched=StitchSkin(p);
        var skin=stitched??model.Nodes[node].Skin;
        if(skin==null||skin.BoneNodes.Length==0||skin.BoneNodes.Length>4096||
            (long)work+skin.BoneNodes.Length>budget)return false;
        work+=skin.BoneNodes.Length;
        int slots=skin.BoneNodesAreMap?SlotCount(skin.BoneNodes):skin.BoneNodes.Length;
        if(slots<=0||slots>BoneCount)return false;
        Span<Matrix4x4> stage=stackalloc Matrix4x4[BoneCount];
        if(!AlloyRenderer.TryDbBoneEvidence(at,id.Value,out var paletteEvidence)||
            !AlloyRenderer.CopyDbSkinPalette(at,stage)||
            !Matrix4x4.Invert(SceneDb.PartWorld[p],out var meshInv))return false;
        int range=DrawRecipe.Range(recipe);uint gen=DrawRecipe.Gen(recipe);
        var root=TreeRoot(own);
        if(!SceneDb.Objects.Valid(root))return false;
        bool named=!skin.BoneNodesAreMap&&skin.BoneNames.Length>0;
        var state=named?_named.Bind[p]:null;
        if(named&&(state==null||!ReferenceEquals(state.Def,skin)||state.Bone.Length!=slots||
            state.Bind.Length!=slots||state.Anchor!=SceneDb.ObjAttachPart[own.Index]||
            state.Root!=root.Index||state.RootGen!=_named.TreeGen[root.Index]||
            state.MeshHandle!=id.Value||state.OwnerHandle!=own.Value||state.RootHandle!=root.Value||
            state.OwnerTreeGen!=_named.TreeGen[own.Index]||
            state.OwnerRevision!=_attachmentOwnerRevision[own.Index]||
            state.RootRevision!=_attachmentOwnerRevision[root.Index]||
            state.BoneHandles.Length!=slots||state.BoneOwners.Length!=slots||state.BoneTreeGens.Length!=slots))return false;
        if(named)
        {
            int anchor=state!.Anchor;
            uint current=anchor>=0&&SceneDb.Parts.LiveAt(anchor)?SceneDb.Parts.IdAt(anchor).Value:0;
            if(state.AnchorHandle!=current||(anchor>=0&&current==0))return false;
        }
        // A stitched table must correspond to the actual private draw recipe,
        // not an authored or recycled recipe that happens to use the same slots.
        if(stitched!=null&&(!_stitch.Held.TryGetValue(p,out var held)||
            held.Recipe!=recipe||held.Gen!=gen))return false;
        Matrix4x4[]? derived=null;
        if(!named&&skin.BindRotation.Length==0&&
            (!_derivedBind.TryGetValue(skin,out derived)||derived.Length!=slots))return false;
        var search=skin.BoneNodesAreMap?root:own;
        int first=SceneDb.ObjPartFirst[search.Index],count=SceneDb.ObjPartCount[search.Index];
        if(first<=0||count<=0||(long)first+count>SceneDb.Parts.High||count>4096)return false;
        var boneModel=skin.BoneNodesAreMap?SceneDb.PartModel[first]:model;
        if(boneModel==null)return false;
        Span<int> bone=stackalloc int[BoneCount];bone.Fill(-1);
        Span<Matrix4x4> binds=stackalloc Matrix4x4[BoneCount];
        ulong resolved=0;
        for(int b=0;b<slots;b++)
        {
            if((long)work+count+skin.BoneNodes.Length>budget)return false;
            work+=count+skin.BoneNodes.Length;
            int n=skin.BoneNodesAreMap?MapNode(skin.BoneNodes,b):skin.BoneNodes[b];
            if(skin.BoneNodesAreMap&&n>=0)
                for(int j=n+1;j<skin.BoneNodes.Length;j++)if(skin.BoneNodes[j]==b)return false;
            int bp=named?state!.Bone[b]:n<0?-1:FindPart(first,count,boneModel,n);
            if(bp<0||!SceneDb.Parts.LiveAt(bp))continue;
            Matrix4x4 bind;
            if(named)
            {
                var bo=SceneDb.PartObj[bp];
                if(!SceneDb.Objects.Valid(bo)||state!.BoneHandles[b]!=SceneDb.Parts.IdAt(bp).Value||
                    state.BoneOwners[b]!=bo.Value||state.BoneTreeGens[b]!=_named.TreeGen[bo.Index])continue;
                bind=state.Bind[b];
            }
            else if(derived!=null)
            {
                // The renderer uses identity on an unresolved derived bind.
                // That fallback is not an attested bone influence.
                if((uint)n>=(uint)model.Nodes.Length||
                    !Matrix4x4.Invert(RestWorld(model,n),out _))continue;
                bind=derived[b];
            }
            else
            {
                if((uint)n>=(uint)skin.BindRotation.Length||
                    (uint)n>=(uint)skin.BindTranslation.Length)continue;
                bind=Matrix4x4.CreateFromQuaternion(skin.BindRotation[n])*
                    Matrix4x4.CreateTranslation(skin.BindTranslation[n]);
            }
            if(!SkinAffine(bind)||Store(bind*SceneDb.PartWorld[bp]*meshInv)!=stage[b])continue;
            bone[b]=bp;binds[b]=bind;resolved|=1UL<<b;
        }
        Span<double> radii=stackalloc double[BoneCount];
        if(!MeshArena.HostSkinInfluenceRadii(range,binds,resolved,radii,ref work,budget,
            out ulong used,out int rangeGen,out double weightUpper))return false;
        var chains=new System.Collections.Generic.List<SkinInfluenceChain>();
        for(int b=0;b<slots;b++)
        {
            if((used&(1UL<<b))==0)continue;
            int bp=bone[b];var owner=SceneDb.PartObj[bp];
            if(!SceneDb.Objects.Valid(owner)||SceneDb.ObjScene[owner.Index]!=SceneDb.ObjScene[own.Index]||
                (owner!=root&&owner!=own))return false;
            int start=SceneDb.ObjPartFirst[owner.Index],length=SceneDb.ObjPartCount[owner.Index];
            var path=new System.Collections.Generic.List<uint>();
            for(int k=bp;k!=-1;)
            {
                if(work>=budget||path.Count>=256||k<start||(long)k>=((long)start+length)||
                    !SceneDb.Parts.LiveAt(k)||SceneDb.PartObj[k]!=owner||SceneDb.PartMerged[k])return false;
                work++;path.Add(SceneDb.Parts.IdAt(k).Value);
                int up=SceneDb.PartParent[k];if(up>=k)return false;k=up;
            }
            chains.Add(new(b,owner.Value,path.ToArray(),binds[b],radii[b]));
        }
        if(chains.Count==0||!SceneDb.Parts.Valid(id)||SceneDb.PartRecipe[p]!=recipe||
            !DrawRecipe.Held(recipe)||DrawRecipe.Gen(recipe)!=gen||DrawRecipe.Range(recipe)!=range||
            SceneDb.PartBoneBase[p]!=at||!ReferenceEquals(stitched,StitchSkin(p))||
            !MeshArena.HostRangeMatches(range,rangeGen)||
            !AlloyRenderer.DbBoneEvidenceMatches(at,paletteEvidence,stage))return false;
        bool published=paletteEvidence.CurrentPublished&&AlloyRenderer.DbPublishedSkinMatches(at,stage);
        result=new(chains.ToArray(),stitched!=null,published,rangeGen,weightUpper,paletteEvidence);return true;
    }

    private static bool SkinAffine(Matrix4x4 m)=>m.M14==0&&m.M24==0&&m.M34==0&&m.M44==1&&
        float.IsFinite(m.M11)&&float.IsFinite(m.M12)&&float.IsFinite(m.M13)&&
        float.IsFinite(m.M21)&&float.IsFinite(m.M22)&&float.IsFinite(m.M23)&&
        float.IsFinite(m.M31)&&float.IsFinite(m.M32)&&float.IsFinite(m.M33)&&
        float.IsFinite(m.M41)&&float.IsFinite(m.M42)&&float.IsFinite(m.M43);
}
#endif
