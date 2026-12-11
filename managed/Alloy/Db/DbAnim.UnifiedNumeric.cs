#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Numerics;
using CX.Services.WorldCollision;

namespace CX.Alloy.Db;

public static unsafe partial class DbAnim
{
    private static bool TryEnvelopeNumericSample(DbId actor,IReadOnlyList<EnvelopePart> expected,
        IReadOnlyList<ActorPoseReference.SkinIdentity> skins,IReadOnlyList<RigidRangeObservation> rigid,
        ref int work,int budget,out double radius)
    {
        radius=0;
        var root=SceneDb.ObjWorld[actor.Index];int s=0,r=0;double max=0;
        Span<Matrix4x4> palette=stackalloc Matrix4x4[64];
        foreach(var e in expected)
        {
            var id=new DbId(e.Part);
            if(!SceneDb.Parts.Valid(id)||SceneDb.PartRecipe[id.Index]!=e.Recipe||
                !DrawRecipe.Held(e.Recipe)||DrawRecipe.Gen(e.Recipe)!=e.Generation||
                DrawRecipe.Range(e.Recipe)!=e.Range)return false;
            int p=id.Index,gen;
            var world=SceneDb.PartWorld[p];
            ActorPoseReference.SkinIdentity skin=default;
            if(e.Skin)
            {
                if(s>=skins.Count)return false;
                skin=skins[s++];gen=skin.RangeGeneration;
                if(skin.Part!=e.Part||SceneDb.PartBoneBase[p]!=skin.BoneBase||
                    !CX.Alloy.AlloyRenderer.CopyDbSkinPalette(skin.BoneBase,palette)||
                    !CX.Alloy.AlloyRenderer.DbBoneEvidenceMatches(skin.BoneBase,skin.Palette,palette))return false;
            }
            else
            {
                if(r>=rigid.Count||rigid[r].Part!=e.Part)return false;
                gen=rigid[r++].RangeGeneration;
            }
            if(!MeshArena.HostNumericRadius(e.Range,e.Skin,palette,world,root.Translation,ref work,budget,
                out double bound,out int current)||current!=gen||
                !MeshArena.HostRangeMatches(e.Range,gen)||SceneDb.PartWorld[p]!=world||
                SceneDb.PartRecipe[p]!=e.Recipe||!DrawRecipe.Held(e.Recipe)||DrawRecipe.Gen(e.Recipe)!=e.Generation||
                DrawRecipe.Range(e.Recipe)!=e.Range||
                (e.Skin&&!CX.Alloy.AlloyRenderer.DbBoneEvidenceMatches(skin.BoneBase,skin.Palette,palette)))return false;
            max=Math.Max(max,bound);
        }
        if(s!=skins.Count||r!=rigid.Count||SceneDb.ObjWorld[actor.Index]!=root)return false;
        radius=max;return true;
    }
}
#endif
