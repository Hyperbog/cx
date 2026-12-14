#if CX_CAMERA_MOTION_REVIEW
using System;
using System.Numerics;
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
    private readonly record struct ReleaseStopScope(ClientArea? Local,nint Action,nint Controller,nint Path,
        nint Points,int Sequence,Vector3 Root);
    private static void InstallReleaseStop(ExtenderLog log)
    {
        _releaseStopReady=ReleaseStop.Boot&&_deliveryReady&&_lifetimeReady&&EmbeddedDriveWindows.BindReleaseStop(log);
        if(ReleaseStop.Boot)log.Info(_releaseStopReady?"[efp-move] restricted host stop prepared":"[efp-move] host stop unavailable");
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
        if(path.IsNull||path.Waypoints==0||!ReleaseGroundStopPolicy.Refuse(new(
            true,local.Input.Serial,local.Input.Serial,local.Tick,Environment.TickCount64,
            local.ControllerEpoch,StableControllerEpoch(),a.Remaining,a.Rebuild,a.Sequence,path.Sequence,
            path.WaypointComponents,true,true)))return default;
        return new(local,action,controller,path.Ptr,path.Waypoints,a.Sequence,root);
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
            path.WaypointComponents,a.Sequence==stop.Sequence,new CNWSObject(actor).Position==stop.Root)))return false;
        // Native route-selection failure uses this same cache invalidation.
        // The native AIActionDrive caller handles result 3, clears driving,
        // resets animation and returns to the native dispatcher. No path
        // memory, root, desired, correction timer or action deletion writes.
        EmbeddedDriveWindows.RetirePath(actor,stop.Sequence);
        return true;
    }
}
#endif
