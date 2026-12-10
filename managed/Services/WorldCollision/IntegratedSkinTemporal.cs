#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using CX.Alloy;
using CX.Alloy.Db;

namespace CX.Services.WorldCollision;

internal enum IntegratedSkinResult
{
    TemporalRefused,IncompleteInventory,UnsupportedOwner,StaleResource,
    MissingSolve,StageSample,CpuPublishedSample
}

// Cold join of actual observed direct-skin resources and one completed
// actor step. No claim of complete geometry, previous-frame timing,
// continuous interval, or movement authority. Attached/rigid parts refuse.
internal static class IntegratedSkinTemporal
{
    internal static IntegratedSkinResult Review(TemporalPoseResult temporal,TemporalPoseStamp pose,
        ActorPartEnvelope[] parts,IReadOnlyList<ActorPoseReference.SkinIdentity> resources,GeometryGap gaps)
    {
        if(temporal!=TemporalPoseResult.OrderedSample||pose.Writers!=PoseWriterGap.None||
            pose.Thread!=Environment.CurrentManagedThreadId||pose.Frame!=RenderSnapshot.FrameSeq||
            !AttachmentContinuity.Same(pose.AttachmentRevision,DbAnim.AttachmentRevision))
            return IntegratedSkinResult.TemporalRefused;
        if(parts.Length==0||parts.Length!=resources.Count||
            (gaps&~(GeometryGap.SceneInventory|GeometryGap.Dynamic|GeometryGap.Material))!=0)
            return IntegratedSkinResult.IncompleteInventory;
        if(DbAnim.ReadTemporalPose(new DbId(pose.Owner))!=pose)return IntegratedSkinResult.TemporalRefused;
        var seen=new HashSet<uint>();
        int work=0;long publication=0;bool published=true;
        for(int i=0;i<parts.Length;i++)
        {
            var part=parts[i];var resource=resources[i];var id=new DbId(part.Part);
            if(part.Object!=pose.Owner||part.Role!=ActorPartRole.Body)return IntegratedSkinResult.UnsupportedOwner;
            if(resource.Part!=part.Part||!seen.Add(part.Part)||!SceneDb.Parts.Valid(id)||
                SceneDb.PartObj[id.Index].Value!=pose.Owner||
                SceneDb.PartRecipe[id.Index]!=resource.Recipe||
                !DrawRecipe.Held(resource.Recipe)||DrawRecipe.Gen(resource.Recipe)!=resource.RecipeGeneration||
                DrawRecipe.Range(resource.Recipe)!=resource.Range||
                !MeshArena.HostRangeMatches(resource.Range,resource.RangeGeneration)||
                SceneDb.PartBoneBase[id.Index]!=resource.BoneBase||
                !DbAnim.TrySkinInfluenceChains(id,ref work,262144,out var skin)||
                skin.RangeGeneration!=resource.RangeGeneration||skin.Palette!=resource.Palette)
                return IntegratedSkinResult.StaleResource;
            var p=skin.Palette.Pose;
            if(p.Owner!=pose.Owner||p.Scene!=pose.Scene||p.Frame!=pose.Frame||p.Thread!=pose.Thread||
                p.Begin!=pose.Begin||p.Solve<=pose.Begin||p.Solve>=pose.End||p.RunGeneration!=pose.RunGeneration)
                return IntegratedSkinResult.MissingSolve;
            if(!skin.Published||skin.Palette.PublishedPose!=p)published=false;
            else if(publication==0)publication=skin.Palette.Publication;
            else if(publication!=skin.Palette.Publication)published=false;
        }
        if(DbAnim.ReadTemporalPose(new DbId(pose.Owner))!=pose)return IntegratedSkinResult.TemporalRefused;
        return published?IntegratedSkinResult.CpuPublishedSample:IntegratedSkinResult.StageSample;
    }
}
#endif
