#if CX_CONTACT_CAPTURE
using System;

namespace CX.Services.WorldCollision;

[Flags]
internal enum ActorRuntimeBlocker
{
    None=0, NativeUnattested=1, InventoryUnattested=2, MutationUnattested=4,
    PoseUnattested=8, EquipmentPolicyUnattested=16, EscapeUnattested=32,
    LegacyConflict=64, GeometryGap=128, UnresolvedContact=256, Ownership=512,
    InvalidMeasurement=1024, TimeBudget=2048, AllocationBudget=4096, WorkBudget=8192
}

// Research-only decision. No boolean supplied by a caller can attest native
// facts. Even ideal synthetic measurements cannot remove these hard blockers.
internal static class ActorRuntimeEligibility
{
    internal const ActorRuntimeBlocker HardBlockers=ActorRuntimeBlocker.NativeUnattested|
        ActorRuntimeBlocker.InventoryUnattested|ActorRuntimeBlocker.MutationUnattested|
        ActorRuntimeBlocker.PoseUnattested|ActorRuntimeBlocker.EquipmentPolicyUnattested|
        ActorRuntimeBlocker.EscapeUnattested|ActorRuntimeBlocker.LegacyConflict;
    internal static ActorRuntimeBlocker Assess(in ActorClearanceReview review,
        in NativeGroundObservation ownership,double maxMs,long maxBytes)
    {
        var result=HardBlockers;
        if(review.Gaps!=GeometryGap.None)result|=ActorRuntimeBlocker.GeometryGap;
        if(review.Contact!=ActorContact.None)result|=ActorRuntimeBlocker.UnresolvedContact;
        if((review.Gaps&GeometryGap.Budget)!=0)result|=ActorRuntimeBlocker.WorkBudget;
        if(NativeGroundContract.Screen(ownership)!=NativeGroundBlocker.NativeUnattested)
            result|=ActorRuntimeBlocker.Ownership;
        if(!double.IsFinite(maxMs)||maxMs<0||maxBytes<0||review.Work<0)
            return result|ActorRuntimeBlocker.InvalidMeasurement;
        if(maxMs>1)result|=ActorRuntimeBlocker.TimeBudget;
        if(maxBytes>65536)result|=ActorRuntimeBlocker.AllocationBudget;
        return result;
    }
}
#endif
