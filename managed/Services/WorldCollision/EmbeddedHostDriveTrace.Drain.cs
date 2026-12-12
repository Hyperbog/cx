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
    [ThreadStatic] private static NativeDrainWindow _drainWindow;
    private sealed record DrainPublication(NativeDrainTicket Ticket,int Thread);
    private static DrainPublication? _drain;
    private static int _drainRows;
    private const int DrainRows=128;
    private static bool DrainAvailable=>Volatile.Read(ref _drainRows)<DrainRows;
    private static void DrainLog(string detail)
    {
        try
        {
            if(Interlocked.Increment(ref _drainRows)<=DrainRows)
                _log?.Info($"[wcs-drain] thread={Environment.CurrentManagedThreadId} tick={Environment.TickCount64} {detail}");
        }
        catch(Exception){/* Observer only. */}
    }
    private static void RevokeDrain()
    { _drainWindow=default;Volatile.Write(ref _drain,null); }
    private static void ObserveDrainIntent(CoordinatedKey key,DriveInputAssociation input,CoordinatedIntent intent)
    {
        if(!DrainAvailable)return;
        try
        {
            var fence=CapturePathFence(key.ActorAddress,key.AreaAddress);
            var ticket=_drainWindow.Observe(key,input.Serial,intent,fence,input.ReleaseGrace,Environment.TickCount64);
            var prior=Volatile.Read(ref _drain);
            if(!ticket.Valid){Volatile.Write(ref _drain,null);return;}
            int thread=Environment.CurrentManagedThreadId;
            if(prior!=null&&prior.Ticket==ticket&&prior.Thread==thread)return;
            Volatile.Write(ref _drain,new DrainPublication(ticket,thread));
            DrainLog($"event=stop_observed stop={ticket.StopInput} active_candidate={ticket.ActiveInput} epoch={key.ControllerEpoch} watch={ticket.Watch} intent={intent}");
        }
        catch(Exception){RevokeDrain();}
    }
    private static void ObserveDrainClient(WalkBoundary sample,int animation,WalkBoundaryEvidence evidence,
        Vector3? nativeStart=null,Vector3? nativeEnd=null)
    {
        if(!DrainAvailable)return;
        try
        {
            var d=Volatile.Read(ref _drain);
            if(d==null||d.Thread!=Environment.CurrentManagedThreadId||
                _coordinated.State.Intent==CoordinatedIntent.Active)return;
            var fence=CapturePathFence(_coordKey.ActorAddress,_coordKey.AreaAddress);
            if(!d.Ticket.Current(_coordKey,fence.Watch,_coordinated.State.Input,Environment.TickCount64))return;
            var kind=NativeDrainReference.Client(sample,animation,fence,evidence);
            if(!ReferenceEquals(d,Volatile.Read(ref _drain))||StableControllerEpoch()!=d.Ticket.Key.ControllerEpoch)return;
            DrainLog($"event=client stop={d.Ticket.StopInput} input_candidate={_coordinated.State.Input} kind={kind} actual={sample.Actual} desired={sample.Desired} count={sample.Count} driving={sample.Driving} server={sample.Server} correction={sample.Correction} animation={animation} mutation={fence.Mutation} evidence={evidence} native_endpoints_observed={nativeStart.HasValue&&nativeEnd.HasValue} native_from={nativeStart} native_to={nativeEnd}");
        }
        catch(Exception){/* Observer only. */}
    }
    // Called only inside the existing validated local-controller AI scope.
    // The immutable publication crosses threads; no client pointer is read
    // on the host. A call spanning a replaced stop is not associated.
    private static DrainPublication? CaptureDrainHost(ClientArea local)
    {
        if(!DrainAvailable)return null;
        var d=Volatile.Read(ref _drain);
        if(d==null||local.Input.Active||!local.Input.ReleaseGrace||
            local.ActorId!=d.Ticket.Key.Actor||local.Id!=d.Ticket.Key.Area||
            StableControllerEpoch()!=d.Ticket.Key.ControllerEpoch||
            !d.Ticket.Current(d.Ticket.Key,d.Ticket.Watch,local.Input.Serial,Environment.TickCount64))return null;
        return d;
    }
    private static void ObserveDrainHost(DrainPublication? d,nint actor,nint area,nint controller,
        uint actorId,uint areaId,long host,uint result,Vector3 start)
    {
        if(d==null||!DrainAvailable)return;
        try
        {
            var local=Volatile.Read(ref _area);
            if(local==null||CaptureDrainHost(local)!=d||!ReferenceEquals(d,Volatile.Read(ref _drain)))return;
            nint server=EmbeddedDriveWindows.Server;
            if(server==0||EmbeddedDriveWindows.IsMultiplayer(server)!=0||
                EmbeddedDriveWindows.FindController(server,actorId)!=controller||
                EmbeddedDriveWindows.GetPlayerObject(controller)!=actor||
                EmbeddedDriveWindows.GetObjectArea(actor)!=area||
                new CNWSObject(actor).Id!=actorId||new CNWSArea(area).Id!=areaId||
                StableControllerEpoch()!=d.Ticket.Key.ControllerEpoch)return;
            Vector3 end=new CNWSObject(actor).Position;
            if(!ReferenceEquals(d,Volatile.Read(ref _drain))||StableControllerEpoch()!=d.Ticket.Key.ControllerEpoch)return;
            var sample=NativeDrainReference.Host(result,start,end,true);
            DrainLog($"event=host_return stop={d.Ticket.StopInput} host={host} native={result} kind={sample.Kind} root_changed={sample.RootChanged} from={start} to={end}");
        }
        catch(Exception){/* Observer only. */}
    }
}
#endif
