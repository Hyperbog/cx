#if CX_CAMERA_MOTION_REVIEW
using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using CX.Engine;
using CX.Framework;
using CX.Services.Camera;
using static CX.Services.WorldCollision.PeninsulaClearancePolicy;

namespace CX.Services.WorldCollision;

public sealed unsafe partial class EmbeddedHostDriveTrace
{
    internal static readonly KnobGroup ReleaseMovementGroup=KnobGroup.Declare("efpmove","Controls","Enhanced First Person",
        order:523,title:"Native movement candidate");
    internal static readonly Knob<bool> ReleaseStop=ReleaseMovementGroup.Toggle("hoststop","Stop filtered host drive continuation",
        false,Tier.ChatOnly,Effect.Restart,help:"Experimental single-player native stop; no body collision enforcement.");
    internal static readonly Knob<bool> ReleaseWallStop=ReleaseMovementGroup.Toggle("wallstop","Sampled body wall approach guard",
        false,Tier.ChatOnly,Effect.Restart,help:"Experimental rigid-body approach guard. Requires hoststop; native recovery and correction retained.");
    internal static readonly Knob<bool> DetailedGeometryReview=ReleaseMovementGroup.Toggle("geometryreview","Detailed diagnostic geometry capture",
        false,Tier.ChatOnly,Effect.Restart,help:"Research-only geometry capture; not required for wall enforcement.");
    // All group-dependent static initializers must follow their group in
    // THIS partial declaration. C# does not specify ordering across parts.
    // Keep RC3 settings here even when their runtime consumers move files.
    internal static readonly Knob<bool> Rc3HostWall=ReleaseMovementGroup.Toggle("hostwall",
        "RC3 prospective host wall veto",false,Tier.ChatOnly,Effect.Restart,
        help:"Restricted scheduled same-thread single-player positive-contact veto. Requires hoststop and wallstop.");
    internal static readonly Knob<bool> Rc3Reconcile=ReleaseMovementGroup.Toggle("hostreconcile",
        "RC3 confirmed local prediction reconciliation",false,Tier.ChatOnly,Effect.Restart,
        help:"Restricted same-count native installation after a current host collision refusal. Requires hostwall.");
    internal static bool WallGuardReady=>_releaseStopReady&&ReleaseWallStop.Boot&&ReviewReady;
    private static bool _releaseStopReady;
    private static delegate* unmanaged<nint,nint,int> _receiveAbort;
    private static HostQueueCopyLayout _abortLayout;
    private static long _releaseHostMutation;
    [ThreadStatic] private static ReleaseAbortStamp _releaseAbort;
    [ThreadStatic] private static long _releaseRefusedSequence;
    private sealed record ReleaseCompletionPublication(ReleaseHostCompletion Value);
    private static ReleaseCompletionPublication? _releaseCompletion;
    [ThreadStatic] private static ReleaseLocalPrediction _releasePrediction;
    [ThreadStatic] private static NativePathFence _releasePredictFence;
    [ThreadStatic] private static int _releaseInstallCount;
    [ThreadStatic] private static bool _releasePredicting;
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
        Volatile.Write(ref _releaseCompletion,null);
        Volatile.Write(ref _rc3Completion,null);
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
        _releaseRefusedSequence=scope.Sequence;
        return true;
    }

    // Only publish a refusal actually executed by this adapter and returned
    // by the enclosing native action, without root movement. No queue lifetime
    // or delivery receipt is inferred, and no host address crosses threads.
    private static void PublishReleaseCompletion(ClientArea local,nint actor,nint area,nint controller,
        long seq,uint result,Vector3 root)
    {
        try
        {
            var abort=_drive.Stop.Abort;
            long now=Environment.TickCount64;
            if(!_releaseStopReady||seq<=0||result!=EmbeddedDriveWindows.DriveRefused||
                !CurrentStop(Volatile.Read(ref _area),local.StopToken,local.ControllerEpoch,now)||
                abort.Mutation!=Interlocked.Read(ref _releaseHostMutation)||!SinglePlayer())return;
            nint server=EmbeddedDriveWindows.Server;
            if(server==0||EmbeddedDriveWindows.GetPlayerObject(controller)!=actor)return;
            var obj=new CNWSObject(actor);
            if(EmbeddedDriveWindows.FindController(server,obj.Id)!=controller||
                !MatchesArea(obj.Id,local.ActorId,ImageNames.ServerIdBit)||
                EmbeddedDriveWindows.GetObjectArea(actor)!=area||
                !MatchesArea(new CNWSArea(area).Id,local.Id,ImageNames.ServerIdBit)||obj.Position!=root)return;
            if(!CurrentStop(Volatile.Read(ref _area),local.StopToken,local.ControllerEpoch,Environment.TickCount64)||
                abort.Mutation!=Interlocked.Read(ref _releaseHostMutation))return;
            Volatile.Write(ref _releaseCompletion,new ReleaseCompletionPublication(new(
                local.StopToken,local.ControllerEpoch,abort.Mutation,now,local.ActorId,local.Id,seq)));
        }
        catch(Exception){/* No publication on an incomplete readback. */}
    }

    private static bool BeginReleasePrediction(nint actor,bool nested)
    {
        if(!_releaseStopReady)return false;
        _releasePrediction=default;
        _rc3Prediction=default;
        if(nested||_releasePredicting)
        {
            _releaseInstallCount=int.MaxValue/2;
            return false;
        }
        var scope=_client;
        var fence=CapturePathFence(actor,scope.Area);
        if(!scope.Input.Active||scope.Actor!=actor||fence.Watch<=0||fence.Epoch<=0||fence.Busy)return false;
        _releasePredictFence=fence;
        _releaseInstallCount=0;
        _releasePredicting=true;
        return true;
    }
    private static bool ReadLocalPrediction(nint actor,nint area,NativePathFence fence,out ReleaseLocalPrediction live)
    {
        live=default;
        if(actor==0||area==0||fence.Watch<=0||fence.Epoch<=0||fence.Busy||
            _pathLifetime.Generation<=0||CameraService.PlayerCreature()!=actor||
            new CNWCObject(actor).AreaPtr!=area)return false;
        var c=new CNWCCreature(actor);
        int count=c.WaypointCount;
        if(count is not(1 or 2)||c.Waypoints==0||c.PathFromServer!=0||c.CorrectionMs!=0||
            c.Driving!=1||JumpPositionService.AirborneFor(actor))return false;
        // Typed bounded array, current native allocation only.
        var points=new ReadOnlySpan<Vector3>((void*)c.Waypoints,count);
        live=new(actor,area,fence.Watch,fence.Epoch,_pathLifetime.Generation,c.Waypoints,count,
            points[0],count==2?points[1]:default);
        return live.Valid&&CapturePathFence(actor,area)==fence;
    }
    private static void FinishReleasePrediction(nint actor,int result)
    {
        try
        {
            var scope=_client;
            var fence=CapturePathFence(actor,scope.Area);
            if(result!=1||_releaseInstallCount!=1||!scope.Input.Active||scope.Actor!=actor||
                fence.Watch!=_releasePredictFence.Watch||fence.Epoch!=_releasePredictFence.Epoch||
                fence.Mutation<=_releasePredictFence.Mutation||fence.Mutation!=_pathLifetime.Generation||
                !ReadLocalPrediction(actor,scope.Area,fence,out var live))return;
            if(new CNWCCreature(actor).WaypointCursor==live.Buffer)
            {
                _releasePrediction=live;
                var l=Volatile.Read(ref _area);
                if(_rc3Ready&&l!=null&&l.Input==scope.Input&&l.Thread==Environment.CurrentManagedThreadId&&
                    l.ControllerEpoch==fence.Epoch&&new CNWCObject(actor).Id==l.ActorId&&new CNWCArea(scope.Area).Id==l.Id)
                    _rc3Prediction=Rc3Stamp(l,live,new CNWCObject(actor).Position);
                PublishRc3ClientWindow();
            }
        }
        catch(Exception){_releasePrediction=default;}
    }

    // Native same-count install replaces only the observed local prediction.
    // A pending correction, changed owner, stale prediction, unconfirmed host
    // refusal, or differing roots retains the ordinary engine path.
    internal static bool TryCancelReleasePrediction(nint actor,nint area,Vector3 desired)
    {
        if(!_releaseStopReady||!_releasePrediction.Valid)return false;
        var local=Volatile.Read(ref _area);
        var completion=Volatile.Read(ref _releaseCompletion);
        if(local==null||completion==null||local.Thread!=Environment.CurrentManagedThreadId||
            !CurrentStop(local,CameraDriveService.M11StopToken,local.ControllerEpoch,Environment.TickCount64)||
            !CameraDriveService.M11KeyboardPath(actor,area,out bool stop)||!stop||
            !completion.Value.Matches(local.StopToken,local.ControllerEpoch,
                Interlocked.Read(ref _releaseHostMutation),Environment.TickCount64,local.ActorId,local.Id))return false;
        if(new CNWCObject(actor).Id!=local.ActorId||new CNWCArea(area).Id!=local.Id)return false;
        var fence=CapturePathFence(actor,area);
        if(!ReadLocalPrediction(actor,area,fence,out var live))return false;
        var c=new CNWCCreature(actor);
        if(!_releasePrediction.Matches(live,fence,c.WaypointCursor,new CNWCObject(actor).Position,
            desired,c.DesiredPos==desired,true,true))return false;
        Span<Vector3> points=stackalloc Vector3[2];
        points.Fill(desired);
        // Recheck state at the native boundary. No count change/free, cursor
        // manipulation, desired/root write or artificial animation command.
        if(!ReferenceEquals(Volatile.Read(ref _releaseCompletion),completion)||
            !ReferenceEquals(Volatile.Read(ref _area),local)||
            !completion.Value.Matches(local.StopToken,StableControllerEpoch(),
                Interlocked.Read(ref _releaseHostMutation),Environment.TickCount64,local.ActorId,local.Id)||
            !CameraDriveService.M11KeyboardPath(actor,area,out stop)||!stop||
            !ReadLocalPrediction(actor,area,fence,out var current)||
            !_releasePrediction.Matches(current,fence,c.WaypointCursor,new CNWCObject(actor).Position,
                desired,c.DesiredPos==desired,true,true))return false;
        _releasePrediction=default; // consume once, even if readback fails
        fixed(Vector3* data=points)InstallObservedPath(actor,(ushort)live.Count,data);
        return true; // operation invoked; native walk remains responsible for arrival
    }

}
#endif
