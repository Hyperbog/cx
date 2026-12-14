#if CX_CONTACT_CAPTURE
using System.Numerics;
namespace CX.Services.WorldCollision;

// The evidence belongs to one currently executing native drive action.
// Zero remaining continuations is not a retirement or abort receipt.
internal readonly record struct ReleaseGroundStopEvidence(bool FilteredStop,long Request,long CurrentRequest,
    long Tick,long Now,long Epoch,long CurrentEpoch,int Remaining,int Rebuild,int Sequence,int PathSequence,
    int Components,bool PathStable,bool RootStable,bool AbortMatched=false);
internal static class ReleaseGroundStopPolicy
{
    internal static bool Refuse(in ReleaseGroundStopEvidence e)=>e.FilteredStop&&
        e.Request>0&&e.Request==e.CurrentRequest&&e.Epoch>0&&e.Epoch==e.CurrentEpoch&&
        e.Now>=e.Tick&&unchecked((ulong)e.Now-(ulong)e.Tick)<250&&
        e.Remaining==0&&e.Rebuild==0&&e.Sequence>=0&&e.Sequence<=255&&
        e.Sequence==e.PathSequence&&e.Components==2&&e.PathStable&&e.RootStable&&e.AbortMatched;
}

internal readonly record struct ReleaseAbortHead(nint List,nint Wrapper,nint Action,int Sequence,int Remaining,int Rebuild)
{
    internal bool Valid=>List!=0&&Wrapper!=0&&Action!=0&&Sequence>=0&&Sequence<=255&&Remaining>=0&&Rebuild==0;
}
// A bounded observation of the native abort's actual count change. It is
// not a queue lifetime proof. Addresses are compared only, never retained
// as authority to dereference a previous native allocation.
internal readonly record struct ReleaseAbortStamp(long StopToken,long Epoch,long Mutation,long Tick,
    nint Actor,nint Area,nint Controller,nint Path,nint Points,Vector3 Root,ReleaseAbortHead Head)
{
    internal bool Valid=>StopToken>0&&Epoch>0&&Mutation>0&&Actor!=0&&Area!=0&&Controller!=0&&
        Path!=0&&Points!=0&&float.IsFinite(Root.X)&&float.IsFinite(Root.Y)&&float.IsFinite(Root.Z)&&Head.Valid;
    internal static bool Observed(in ReleaseAbortStamp before,in ReleaseAbortStamp after,int result)
        =>result==1&&before.Valid&&after.Valid&&before.Head.Remaining>0&&after.Head.Remaining==0&&
        after.Tick>=before.Tick&&unchecked((ulong)after.Tick-(ulong)before.Tick)<250&&
        (before with {Tick=after.Tick,Head=before.Head with {Remaining=0}})==after;
    internal bool Matches(long token,long epoch,long mutation,long now,nint actor,nint area,nint controller,
        nint path,nint points,nint action,int sequence,Vector3 root)
        =>Valid&&Head.Remaining==0&&token==StopToken&&epoch==Epoch&&mutation==Mutation&&
        now>=Tick&&unchecked((ulong)now-(ulong)Tick)<250&&Actor==actor&&Area==area&&Controller==controller&&
        Path==path&&Points==points&&Head.Action==action&&Head.Sequence==sequence&&Root==root;
}
#endif
