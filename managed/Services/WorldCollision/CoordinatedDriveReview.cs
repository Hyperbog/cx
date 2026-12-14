#if CX_CONTACT_CAPTURE
using System;
using CX.Services.Camera;

namespace CX.Services.WorldCollision;

internal enum CoordinatedIntent { Active, FilteredStop, Released }
internal enum CoordinatedPhase { Unobserved, ActiveInput, Draining, QuietClientSample, NativeTakeover, Invalid }
[Flags]
internal enum LegacyCorrectionGroup { None=0, Input=1, Redirect=2, Restore=4, Rewind=8, All=15 }
internal readonly record struct CoordinatedKey(uint Actor,uint Area,nint ActorAddress,nint AreaAddress,long ControllerEpoch)
{
    internal bool Valid=>Actor!=0&&Area!=0&&ActorAddress!=0&&AreaAddress!=0&&ControllerEpoch>0;
}
// Capture identity is scoped to a diagnostic publication, not a reusable lease.
// Point and chord stores have independent revision namespaces.
internal readonly record struct CoordinatedGeometryIdentity(long Capture,int Thread,uint Scene,uint Body)
{
    internal bool Valid=>Capture>0&&Thread>0&&Scene!=0&&Body!=0;
    internal bool Matches(GeometryRevision world)=>Valid&&world.Scene==Scene&&world.Revision>0;
}
internal readonly record struct CoordinatedGeometrySample(CoordinatedGeometryIdentity Identity,long Frame,GeometryRevision World,int Parts,
    ActorClearanceReview Sample,ActorMotionReview Interval,double Milliseconds,long Bytes)
{
    internal PhysicalSurfaceSummary Physical { get; init; }=PhysicalSurfaceSummary.Unknown;
    internal ActorCompoundSample? Compound { get; init; }
    internal CompoundSweepResult CompoundPoint { get; init; }=CompoundSweepResult.Unknown();
    internal CompoundSweepResult CompoundChord { get; init; }=CompoundSweepResult.Unknown();
    internal SampledFinitePlan? FinitePlan { get; init; }
}
internal readonly record struct CoordinatedState(CoordinatedPhase Phase,CoordinatedIntent Intent,
    long Input,WalkBoundaryEvidence Evidence,bool DesiredEdited)
{
    // One indivisible future handoff, not four independent enable switches.
    // Current native/geometry producers cannot attest the replacement.
    internal CoordinatedGeometrySample? Geometry { get; init; }
    internal GroundInputChoice? LegacyInput { get; init; }
    internal NativeCommandResult? Command { get; init; }
    internal LegacyCorrectionGroup ObservedEdits { get; init; }
    internal bool CommandRecorded { get; init; }
    internal bool WalkObserved { get; init; }
    // Keep hazards for this input even if a later sample appears quiet.
    internal MovementHandoffGap ObservedHazards { get; init; }
    internal MovementHandoffReview Handoff=>MovementHandoffReference.Assess(this);
    internal LegacyCorrectionGroup Legacy=>Handoff.Legacy;
    internal ActorRuntimeBlocker Blockers=>ActorRuntimeEligibility.HardBlockers;
}
internal struct CoordinatedDriveReview
{
    private CoordinatedKey _key;
    private CoordinatedState _state;
    internal CoordinatedState State=>_state;
    internal void Revoke(){_key=default;_state=default;}
    internal bool Input(CoordinatedKey key,long serial,CoordinatedIntent intent)
    {
        if(!key.Valid||serial<=0||!Enum.IsDefined(intent)||
            (_key==key&&serial<=_state.Input)){Revoke();return false;}
        _key=key;
        _state=new(intent==CoordinatedIntent.Active?CoordinatedPhase.ActiveInput:CoordinatedPhase.Draining,
            intent,serial,WalkBoundaryEvidence.None,false);
        return true;
    }
    internal bool Matches(CoordinatedKey key)=>key.Valid&&key==_key&&_state.Input>0;
    internal bool RecordInputFilter(CoordinatedKey key,long input,GroundInputChoice choice)
    {
        if(!Matches(key)||input!=_state.Input||!Enum.IsDefined(choice.Kind)||
            !float.IsFinite(choice.Forward)||!float.IsFinite(choice.Side)||
            Math.Abs(choice.Forward)>1||Math.Abs(choice.Side)>1||_state.LegacyInput.HasValue)return false;
        _state=_state with { LegacyInput=choice,ObservedEdits=_state.ObservedEdits|
            (choice.Kind is GroundInputKind.Axis or GroundInputKind.Stopped?LegacyCorrectionGroup.Input:0) };
        return true;
    }
    internal bool RecordCommand(CoordinatedKey key,long input,NativeCommandResult result)
    {
        if(!Matches(key)||input!=_state.Input)return false;
        if(_state.CommandRecorded){_state=_state with { Command=null };return false;}
        _state=_state with { CommandRecorded=true,Command=result };return true;
    }
    internal bool RecordWalkEffects(CoordinatedKey key,long input,LegacyCorrectionGroup edits)
    {
        const LegacyCorrectionGroup allowed=LegacyCorrectionGroup.Redirect|LegacyCorrectionGroup.Restore|LegacyCorrectionGroup.Rewind;
        if(!Matches(key)||input!=_state.Input||(edits&~allowed)!=0)return false;
        _state=_state with { WalkObserved=true,ObservedEdits=_state.ObservedEdits|edits };
        return true;
    }
    internal bool AttachGeometry(CoordinatedKey key,long input,in CoordinatedGeometrySample sample)
    {
        if(!Matches(key)||input!=_state.Input||sample.Frame<0||
            !sample.Identity.Matches(sample.World)||
            sample.World.Session!=(ulong)key.ControllerEpoch||sample.Parts<=0||
            sample.Parts>ActorClearanceReference.MaxParts||!double.IsFinite(sample.Milliseconds)||
            sample.Milliseconds<0||sample.Bytes<0||
            (_state.Geometry is { } prior&&(sample.Frame<=prior.Frame||
                sample.Identity.Capture<=prior.Identity.Capture||
                sample.Identity.Thread!=prior.Identity.Thread||
                sample.Identity.Scene!=prior.Identity.Scene||
                sample.Identity.Body!=prior.Identity.Body)))return false;
        // Live producer has no declared interval. Refuse accidental promotion
        // from endpoints to a continuous-motion result even in review mode.
        if(sample.Interval.Contact!=ActorMotionContact.Unknown||
            sample.Interval.Gaps==GeometryGap.None)return false;
        if(sample.FinitePlan is { } finite&&(finite.Revision!=sample.World||
            finite.NativeAuthority||sample.Compound==null||finite.Root!=sample.Compound.Root))return false;
        _state=_state with { Geometry=sample };
        return true;
    }
    internal static bool Locomotion(int anim)=>anim is 2 or 3 or 4 or 0x4e or 0x4f or (>=0x54 and <=0x57);
    internal bool Sample(CoordinatedKey key,in WalkBoundary s,int animation,
        WalkBoundaryEvidence evidence=WalkBoundaryEvidence.None,bool desiredEdited=false)
    {
        if(!Matches(key)){Revoke();return false;}
        var phase=CoordinatedPhase.Draining;
        if(!FiniteWallFace.Finite(s.Actual)||!FiniteWallFace.Finite(s.Desired)||s.Count<0||s.Correction<0||
            animation<0||(evidence&WalkBoundaryEvidence.Invalid)!=0)phase=CoordinatedPhase.Invalid;
        else if(s.Server!=0||s.Correction!=0)phase=CoordinatedPhase.NativeTakeover;
        else if(_state.Intent==CoordinatedIntent.Active)phase=CoordinatedPhase.ActiveInput;
        else if(s.Count==0&&s.Driving==0&&s.Actual==s.Desired&&!Locomotion(animation))
            phase=CoordinatedPhase.QuietClientSample;
        // Quiet is a single local readback, never host retirement or an
        // authorization to restart. Recovery/host work can still be pending.
        var hazards=_state.ObservedHazards;
        if(phase==CoordinatedPhase.Invalid)hazards|=MovementHandoffGap.Scope;
        if(phase==CoordinatedPhase.NativeTakeover||(evidence&WalkBoundaryEvidence.OwnershipChanged)!=0)
            hazards|=MovementHandoffGap.Takeover;
        if(desiredEdited||(evidence&(WalkBoundaryEvidence.PreparationChanged|WalkBoundaryEvidence.LegacyPathChanged|
            WalkBoundaryEvidence.LegacyRootChanged|WalkBoundaryEvidence.LegacyRewind))!=0)
            hazards|=MovementHandoffGap.LegacyEdits;
        _state=_state with { Phase=phase,Evidence=evidence,DesiredEdited=desiredEdited,ObservedHazards=hazards };
        return true;
    }
}
#endif
