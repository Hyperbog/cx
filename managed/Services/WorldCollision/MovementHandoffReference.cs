#if CX_CONTACT_CAPTURE
using System;

namespace CX.Services.WorldCollision;

[Flags]
internal enum MovementHandoffGap
{
    None=0, Scope=1, InputMissing=2, CommandMissing=4, CommandUnresolved=8,
    WalkMissing=16, LegacyEdits=32, GeometryMissing=64, GeometryIncomplete=128,
    IntervalUnattested=256, PhysicalUnattested=512, ResidualUnattested=1024,
    RouteUnattested=2048, Cost=4096, Takeover=8192
}

// One retrospective review, never a transition token. A default value
// retains the entire legacy group. No individual bypass is representable.
internal readonly record struct MovementHandoffReview(MovementHandoffGap Gaps)
{
    internal LegacyCorrectionGroup Legacy=>LegacyCorrectionGroup.All;
    internal ActorRuntimeBlocker Blockers=>ActorRuntimeEligibility.HardBlockers;
    internal bool ReplacementEnabled=>false;
}
internal static class MovementHandoffReference
{
    internal static MovementHandoffReview Assess(in CoordinatedState s)
    {
        // No producer attests residual host retirement or actual native
        // route yet. No amount of same-input observations clears these.
        var g=MovementHandoffGap.ResidualUnattested|MovementHandoffGap.RouteUnattested|s.ObservedHazards;
        if(s.Input<=0||s.Phase is CoordinatedPhase.Unobserved or CoordinatedPhase.Invalid)
            g|=MovementHandoffGap.Scope;
        if(s.Phase==CoordinatedPhase.NativeTakeover||
            (s.Evidence&WalkBoundaryEvidence.OwnershipChanged)!=0)g|=MovementHandoffGap.Takeover;
        if(!s.LegacyInput.HasValue)g|=MovementHandoffGap.InputMissing;
        if(s.Command is not { } c)g|=MovementHandoffGap.CommandMissing;
        else if(c.Kind!=NativeCommandEndKind.SingleMatchedAttempt||c.Attempts!=1||
            c.Matched!=1||c.Last!=NativeCommandAttemptKind.MatchedActive)
            g|=MovementHandoffGap.CommandUnresolved;
        if(!s.WalkObserved)g|=MovementHandoffGap.WalkMissing;
        if(s.ObservedEdits!=0||s.DesiredEdited||(s.Evidence&(WalkBoundaryEvidence.PreparationChanged|
            WalkBoundaryEvidence.LegacyPathChanged|WalkBoundaryEvidence.LegacyRootChanged|
            WalkBoundaryEvidence.LegacyRewind))!=0)g|=MovementHandoffGap.LegacyEdits;
        if(s.Geometry is not { } geo)g|=MovementHandoffGap.GeometryMissing;
        else
        {
            if(geo.Sample.Gaps!=0||geo.Sample.Contact!=ActorContact.None||
                geo.Compound==null||geo.Compound.Numeric!=geo.Parts||
                geo.CompoundPoint.Kind!=CompoundReviewKind.NoCandidateContact||
                geo.CompoundPoint.Gaps!=0)g|=MovementHandoffGap.GeometryIncomplete;
            if(geo.Interval.Contact!=ActorMotionContact.None||geo.Interval.Gaps!=0)
                g|=MovementHandoffGap.IntervalUnattested;
            if(!geo.Physical.Observed||geo.Physical.Gaps!=0)g|=MovementHandoffGap.PhysicalUnattested;
            if(!double.IsFinite(geo.Milliseconds)||geo.Milliseconds<0||geo.Milliseconds>1||
                geo.Bytes<0||geo.Bytes>65536)g|=MovementHandoffGap.Cost;
        }
        return new(g);
    }
}
#endif
