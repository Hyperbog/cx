#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using CX.Services.WorldCollision;

namespace CX.Alloy.Db;

public static unsafe partial class DbAnim
{
    // Join sampled bone identity and per-part declared ranges. Do not
    // accept an attachment factor observed only at a single instant.
    internal static bool TryDeclaredLocalInfluence(DbId actor,SkinInfluenceChain influence,
        CommonAnchorObservation anchor,IReadOnlyDictionary<uint,PoseRangeLink> ranges,
        ref int work,int budget,out double radius)
    {
        radius=0;
        if(influence.Owner!=actor.Value||anchor.Actor!=actor.Value||influence.Parts.Length==0||
            anchor.Part!=influence.Parts[0]||anchor.Links.Length!=influence.Parts.Length||
            anchor.Links.Length>256)return false;
        Span<PoseRangeLink> path=stackalloc PoseRangeLink[anchor.Links.Length];
        for(int i=0;i<path.Length;i++)
        {
            if(work>=budget)return false;work++;
            var observed=anchor.Links[i];
            if(observed.Kind!=CommonAnchorLinkKind.LocalPart||observed.Owner!=actor.Value||
                observed.Part!=influence.Parts[i]||!ranges.TryGetValue(observed.Part,out var range)||
                range.Owner!=observed.Owner||range.Parent!=observed.Parent)return false;
            path[i]=range;
        }
        return PosedIntervalReference.PathRadius(influence.BindRadius,path,anchor.Part,actor.Value,
            ref work,budget,out radius);
    }
}
#endif
