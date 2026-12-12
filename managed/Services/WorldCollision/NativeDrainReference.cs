#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// Stop intent observed after an active watched input. No assertion that
// any abort was transmitted, delivered, or applied to a particular action.
internal readonly record struct NativeDrainTicket(CoordinatedKey Key,long Watch,long ActiveInput,long StopInput,long Tick)
{
    internal bool Valid=>Key.Valid&&Watch>0&&ActiveInput>0&&StopInput>ActiveInput;
    internal bool Current(CoordinatedKey key,long watch,long input,long now)=>
        Valid&&key==Key&&watch==Watch&&input>=StopInput&&now>=Tick&&
        unchecked((ulong)now-(ulong)Tick)<=1500;
}
internal struct NativeDrainWindow
{
    private CoordinatedKey _key;
    private long _watch,_input;
    private bool _active;
    private NativeDrainTicket _ticket;
    internal NativeDrainTicket Observe(CoordinatedKey key,long input,CoordinatedIntent intent,
        NativePathFence fence,bool grace,long now)
    {
        if(!key.Valid||input<=0||!Enum.IsDefined(intent)||fence.Watch<=0||
            fence.Epoch!=key.ControllerEpoch||fence.Busy||
            (_key==key&&input<=_input)){this=default;return default;}
        bool same=_key==key&&_watch==fence.Watch;
        if(!same){_active=false;_ticket=default;}
        if(intent==CoordinatedIntent.Active){_active=!grace;_ticket=default;}
        else
        {
            if(grace&&same&&_active)_ticket=new(key,fence.Watch,_input,input,now);
            _active=false;
            if(!grace)_ticket=default;
        }
        _key=key;_watch=fence.Watch;_input=input;
        return _ticket.Current(key,fence.Watch,input,now)?_ticket:default;
    }
}
internal enum DrainClientKind { Unknown,Pending,QuietLocal,NativeTakeover }
internal enum DrainHostKind { Unknown,ContinuingReturn,NoncontinuingReturn }
internal readonly record struct DrainHostSample(DrainHostKind Kind,bool RootChanged);
internal static class NativeDrainReference
{
    internal static DrainClientKind Client(in WalkBoundary s,int animation,NativePathFence fence,
        WalkBoundaryEvidence evidence)
    {
        if(fence.Watch<=0||fence.Busy||s.Count<0||s.Correction<0||animation<0||
            !FiniteWallFace.Finite(s.Actual)||!FiniteWallFace.Finite(s.Desired)||
            (evidence&WalkBoundaryEvidence.Invalid)!=0)return DrainClientKind.Unknown;
        if(s.Server!=0||s.Correction!=0||(evidence&WalkBoundaryEvidence.OwnershipChanged)!=0)
            return DrainClientKind.NativeTakeover;
        if(s.Count==0&&s.Driving==0&&s.Actual==s.Desired&&!CoordinatedDriveReview.Locomotion(animation))
            return DrainClientKind.QuietLocal;
        return DrainClientKind.Pending;
    }
    // The AI invocation return precedes dispatch cleanup. Result 3 can
    // follow recovery or door effects. Even zero displacement is not
    // acknowledgment, and neither endpoint bounds the traversed route.
    internal static DrainHostSample Host(uint result,Vector3 start,Vector3 end,bool same)=>
        !same||!FiniteWallFace.Finite(start)||!FiniteWallFace.Finite(end)?default:
        new(result==1?DrainHostKind.ContinuingReturn:result is 2 or 3?
            DrainHostKind.NoncontinuingReturn:DrainHostKind.Unknown,start!=end);
}
#endif
