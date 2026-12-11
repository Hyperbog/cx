#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using CX.Services.WorldCollision;

namespace CX.Alloy.Db;

// Mathematical actor-local bone-space envelope over the executed clip
// interval, not an enclosure of the prior actual pose or world motion.
internal readonly record struct ExecutedSkinRange(float From,float To,int Parts,double Radius);
public static unsafe partial class DbAnim
{
    internal static bool TryExecutedSkinRange(IntegratedSkinResult integrated,TemporalPoseStamp pose,
        ActorPartEnvelope[] parts,IReadOnlyList<ActorPoseReference.SkinIdentity> resources,
        ref int work,int budget,out ExecutedSkinRange result)
    {
        result=default;
        if(integrated is not (IntegratedSkinResult.StageSample or IntegratedSkinResult.CpuPublishedSample)||
            parts.Length==0||parts.Length!=resources.Count||
            parts.Length>ActorClearanceReference.MaxParts)return false;
        var actor=new DbId(pose.Owner);var scene=new DbId(pose.Scene);
        if(!TryExecutedAnimationHierarchy(actor,pose,ref work,budget,out var tree))return false;
        var links=new Dictionary<uint,PoseRangeLink>();
        foreach(var link in tree.Links)if(!links.TryAdd(link.Part,link))return false;
        var seen=new HashSet<uint>();
        double max=0;
        for(int i=0;i<parts.Length;i++)
        {
            var part=parts[i];var resource=resources[i];var id=new DbId(part.Part);
            if(part.Object!=pose.Owner||part.Role!=ActorPartRole.Body||resource.Part!=part.Part||
                !seen.Add(part.Part)||!SceneDb.Parts.Valid(id)||SceneDb.PartObj[id.Index]!=actor||
                SceneDb.PartRecipe[id.Index]!=resource.Recipe||!DrawRecipe.Held(resource.Recipe)||
                DrawRecipe.Gen(resource.Recipe)!=resource.RecipeGeneration||
                DrawRecipe.Range(resource.Recipe)!=resource.Range||
                SceneDb.PartBoneBase[id.Index]!=resource.BoneBase||
                !MeshArena.HostRangeMatches(resource.Range,resource.RangeGeneration)||
                !TrySkinInfluenceChains(id,ref work,budget,out var skin)||
                skin.RangeGeneration!=resource.RangeGeneration||skin.Palette!=resource.Palette)return false;
            var producer=skin.Palette.Pose;
            if(producer.Owner!=pose.Owner||producer.Scene!=pose.Scene||producer.Frame!=pose.Frame||
                producer.Thread!=pose.Thread||producer.Begin!=pose.Begin||producer.Solve<=pose.Begin||
                producer.Solve>=pose.End||producer.RunGeneration!=pose.RunGeneration)return false;
            var radii=new double[skin.Chains.Length];
            for(int b=0;b<radii.Length;b++)
            {
                var influence=skin.Chains[b];
                if(influence.Parts.Length==0||!TryCommonAnchor(scene,actor,new DbId(influence.Parts[0]),
                    ref work,budget,out var anchor)||!TryDeclaredLocalInfluence(actor,influence,anchor,
                    links,ref work,budget,out radii[b]))return false;
            }
            if(!PosedIntervalReference.WeightedRadius(radii,skin.WeightUpper,0,out double radius))return false;
            max=Math.Max(max,radius);
        }
        if(!ExecutedRun(actor,pose,out _))return false;
        result=new(tree.From,tree.To,parts.Length,max);return true;
    }
}
#endif
