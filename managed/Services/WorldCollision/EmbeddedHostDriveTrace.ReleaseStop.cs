#if CX_CAMERA_MOTION_REVIEW
using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using CX.Engine;
using CX.Framework;
using static CX.Services.WorldCollision.PeninsulaClearancePolicy;

namespace CX.Services.WorldCollision;

public sealed unsafe partial class EmbeddedHostDriveTrace
{
    internal static readonly KnobGroup ReleaseMovementGroup=KnobGroup.Declare("efpmove","Controls","Enhanced First Person",
        order:523,title:"Native movement candidate");
    internal static readonly Knob<bool> ReleaseStop=ReleaseMovementGroup.Toggle("hoststop","Stop filtered host drive continuation",
        false,Tier.ChatOnly,Effect.Restart,help:"Experimental single-player native stop; no body collision enforcement.");
    private static bool _releaseStopReady;
    private static delegate* unmanaged<nint,nint,int> _receiveAbort;
    private static HostQueueCopyLayout _abortLayout;
    private static long _releaseHostMutation;
    [ThreadStatic] private static ReleaseAbortStamp _releaseAbort;
    private readonly record struct ReleaseStopScope(ClientArea? Local,nint Action,nint Controller,nint Path,
        nint Points,int Sequence,Vector3 Root,ReleaseAbortStamp Abort);
    private static void InstallReleaseStop(ExtenderLog log,HookService hooks)
    {
        if(!ReleaseStop.Boot)return;
        if(_deliveryReady&&_lifetimeReady&&EmbeddedDriveWindows.BindReleaseStop(log)&&
            EngineLayout.TryHostQueueCopyLayout(log,out _abortLayout))
            _receiveAbort=(delegate* unmanaged<nint,nint,int>)hooks.InstallAt(EmbeddedDriveWindows.ReceiveAbortDrive,
                (nint)(delegate* unmanaged<nint,nint,int>)&OnReceiveAbort,"EFP native abort observation");
        _releaseStopReady=_receiveAbort!=null;
        log.Info(_releaseStopReady?"[efp-move] restricted host stop prepared":"[efp-move] host stop unavailable");
    }
    private static void InvalidateReleaseAbort()
    {
        if(!_releaseStopReady)return;
        Interlocked.Increment(ref _releaseHostMutation);
        _releaseAbort=default;
    }
    private static bool CurrentStop(ClientArea? local,long token,long epoch,long now)=>
        local!=null&&local.FilteredStop&&!local.Input.Active&&local.StopToken==token&&token>0&&
        local.ControllerEpoch==epoch&&epoch>0&&epoch==StableControllerEpoch()&&
        now>=local.Tick&&unchecked((ulong)now-(ulong)local.Tick)<LeaseMs;
    private static bool ReadAbort(nint controller,long token,long epoch,long mutation,out ReleaseAbortStamp stamp)
    {
        stamp=default;
        var local=Volatile.Read(ref _area);long now=Environment.TickCount64;
        if(!_releaseStopReady||controller==0||!CurrentStop(local,token,epoch,now)||
            mutation!=Interlocked.Read(ref _releaseHostMutation)||!SinglePlayer())return false;
        nint actor=EmbeddedDriveWindows.GetPlayerObject(controller);
        if(actor==0)return false;
        uint id=new CNWSObject(actor).Id;
        nint server=EmbeddedDriveWindows.Server;
        nint area=EmbeddedDriveWindows.GetObjectArea(actor);
        if(server==0||area==0||EmbeddedDriveWindows.FindController(server,id)!=controller||
            !MatchesArea(id,local!.ActorId,ImageNames.ServerIdBit)||
            !MatchesArea(new CNWSArea(area).Id,local.Id,ImageNames.ServerIdBit))return false;
        if(!HostQueueCopyReader.TryAbortHead(actor,_abortLayout,EngineLayout.HostDriveActionSequence,
            EngineLayout.HostDriveActionRemaining,EngineLayout.HostDriveActionRebuild,out var head))return false;
        var path=new CNWSCreature(actor).DrivePath;
        if(path.IsNull||path.WaypointComponents!=2||path.Sequence!=head.Sequence||path.Waypoints==0)return false;
        var sample=new ReleaseAbortStamp(token,epoch,mutation,now,actor,area,controller,path.Ptr,path.Waypoints,
            new CNWSObject(actor).Position,head);
        if(!sample.Valid||!CurrentStop(Volatile.Read(ref _area),token,epoch,Environment.TickCount64)||
            mutation!=Interlocked.Read(ref _releaseHostMutation))return false;
        stamp=sample;return true;
    }
    [UnmanagedCallersOnly]
    private static int OnReceiveAbort(nint message,nint player)
    {
        InvalidateReleaseAbort();
        ReleaseAbortStamp before=default;
        try
        {
            var local=Volatile.Read(ref _area);
            if(_releaseStopReady&&message!=0&&local!=null)
                ReadAbort(player,local.StopToken,local.ControllerEpoch,Interlocked.Read(ref _releaseHostMutation),out before);
        }
        catch(Exception){before=default;}
        int result=_receiveAbort(message,player);
        try
        {
            if(before.Valid&&ReadAbort(player,before.StopToken,before.Epoch,before.Mutation,out var after)&&
                ReleaseAbortStamp.Observed(before,after,result))_releaseAbort=after;
        }
        catch(Exception){_releaseAbort=default;}
        return result;
    }
    private static ReleaseStopScope CaptureReleaseStop(ClientArea local,nint actor,nint action,nint area,nint controller,Vector3 root)
    {
        if(!_releaseStopReady||!local.FilteredStop||local.ControllerEpoch<=0||
            local.ControllerEpoch!=StableControllerEpoch()||!ReferenceEquals(Volatile.Read(ref _area),local)||
            action==0||controller==0||area==0||!FiniteWallFace.Finite(root))return default;
        // This pointer is valid only during this synchronous AIActionDrive
        // invocation. Never store it in a publication or use it after return.
        var a=new CNWSDriveAction(action);
        var path=new CNWSCreature(actor).DrivePath;
        var abort=_releaseAbort;
        if(path.IsNull||path.Waypoints==0||!ReleaseGroundStopPolicy.Refuse(new(
            true,local.Input.Serial,local.Input.Serial,local.Tick,Environment.TickCount64,
            local.ControllerEpoch,StableControllerEpoch(),a.Remaining,a.Rebuild,a.Sequence,path.Sequence,
            path.WaypointComponents,true,true,abort.Matches(local.StopToken,local.ControllerEpoch,
                Interlocked.Read(ref _releaseHostMutation),Environment.TickCount64,actor,area,controller,
                path.Ptr,path.Waypoints,action,a.Sequence,root))))return default;
        return new(local,action,controller,path.Ptr,path.Waypoints,a.Sequence,root,abort);
    }
    private static bool TryRefuseReleaseStop(HostDrive scope,nint actor,Vector3 start)
    {
        var stop=scope.Stop;var local=stop.Local;
        if(!_releaseStopReady||local==null||scope.Actor!=actor||start!=stop.Root||
            !ReferenceEquals(Volatile.Read(ref _area),local)||!SinglePlayer())return false;
        nint server=EmbeddedDriveWindows.Server;
        uint id=new CNWSObject(actor).Id;
        if(server==0||EmbeddedDriveWindows.FindController(server,id)!=stop.Controller||
            EmbeddedDriveWindows.GetPlayerObject(stop.Controller)!=actor||
            EmbeddedDriveWindows.GetObjectArea(actor)!=scope.Area||
            !MatchesArea(id,local.ActorId,ImageNames.ServerIdBit)||
            !MatchesArea(new CNWSArea(scope.Area).Id,local.Id,ImageNames.ServerIdBit))return false;
        var path=new CNWSCreature(actor).DrivePath;
        if(path.IsNull||path.Ptr!=stop.Path||path.Waypoints!=stop.Points)return false;
        var a=new CNWSDriveAction(stop.Action);
        var current=Volatile.Read(ref _area);
        if(!ReferenceEquals(current,local)||!ReleaseGroundStopPolicy.Refuse(new(
            local.FilteredStop,local.Input.Serial,current!.Input.Serial,local.Tick,Environment.TickCount64,
            local.ControllerEpoch,StableControllerEpoch(),a.Remaining,a.Rebuild,a.Sequence,path.Sequence,
            path.WaypointComponents,a.Sequence==stop.Sequence,new CNWSObject(actor).Position==stop.Root,
            _releaseAbort==stop.Abort&&stop.Abort.Matches(local.StopToken,local.ControllerEpoch,
                Interlocked.Read(ref _releaseHostMutation),Environment.TickCount64,actor,scope.Area,stop.Controller,
                path.Ptr,path.Waypoints,stop.Action,a.Sequence,start))))return false;
        // Consume before the native cache call; never use the same receipt twice.
        _releaseAbort=default;
        // Native route-selection failure uses this same cache invalidation.
        // The native AIActionDrive caller handles result 3, clears driving,
        // resets animation and returns to the native dispatcher. No path
        // memory, root, desired, correction timer or action deletion writes.
        EmbeddedDriveWindows.RetirePath(actor,stop.Sequence);
        return true;
    }
}
#endif
