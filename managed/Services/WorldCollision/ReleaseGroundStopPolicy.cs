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

internal readonly record struct ReleaseHostCompletion(long Token,long Epoch,long Mutation,long Tick,
    uint Actor,uint Area,long NativeCall)
{
    internal bool Matches(long token,long epoch,long mutation,long now,uint actor,uint area)=>
        Token>0&&Epoch>0&&Mutation>0&&NativeCall>0&&Actor!=0&&Area!=0&&
        Token==token&&Epoch==epoch&&Mutation==mutation&&Actor==actor&&Area==area&&
        now>=Tick&&unchecked((ulong)now-(ulong)Tick)<250;
}

// Observed successful keyboard prediction; addresses never authorize a
// dereference. The live adapter must first reacquire the actor and buffer.
internal readonly record struct ReleaseLocalPrediction(nint Actor,nint Area,long Watch,long Epoch,
    long Generation,nint Buffer,int Count,Vector3 First,Vector3 Second)
{
    private static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    internal bool Valid=>Actor!=0&&Area!=0&&Watch>0&&Epoch>0&&Generation>0&&Buffer!=0&&
        Count is 1 or 2&&Finite(First)&&(Count==1||Finite(Second));
    internal bool Matches(in ReleaseLocalPrediction live,NativePathFence fence,nint cursor,
        Vector3 actual,Vector3 desired,bool nativeLocal,bool stopped,bool hostCompleted)
    {
        if(!Valid||this!=live||!nativeLocal||!stopped||!hostCompleted||
            fence.Watch!=Watch||fence.Epoch!=Epoch||fence.Mutation<Generation||fence.Busy||
            !Finite(actual)||actual!=desired)return false;
        if(cursor!=Buffer&&(Count!=2||cursor<Buffer||cursor-Buffer!=3*sizeof(float)))return false;
        // Cancel only bounded existing predictions on the same floor.
        // The replacement points are all the exact existing desired root.
        if(First.Z!=desired.Z||Vector3.DistanceSquared(First,desired)>16f)return false;
        return Count==1||(Second.Z==desired.Z&&Vector3.DistanceSquared(Second,desired)<=16f);
    }
}
#endif
