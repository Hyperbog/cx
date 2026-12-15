#if CX_CAMERA_MOTION_REVIEW
using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using CX.Engine;
using CX.Framework;
using CX.Services.Camera;

namespace CX.Services.WorldCollision;

public sealed unsafe partial class EmbeddedHostDriveTrace
{
    private static delegate* unmanaged<nint,ushort,Vector3*,void> _installPath;
    private static delegate* unmanaged<nint,int> _advancePath;
    private static delegate* unmanaged<nint,Vector3*,uint,ushort,byte,byte,void> _driveControl;
    private static bool _lifetimeReady;
    private static long _lifetimeSerial;
    [ThreadStatic] private static nint _watchedActor,_watchedArea;
    [ThreadStatic] private static NativePathLifetime _pathLifetime;
    [ThreadStatic] private static long _watchSerial,_watchEpoch;
    [ThreadStatic] private static int _pathWriterDepth;
    private sealed record WirePublication(NativeWireAttempt Attempt,long ControllerEpoch);
    private static WirePublication? _wire;

    private static void InstallLifetime(ExtenderLog log,HookService hooks)
    {
        if(!EmbeddedDriveWindows.BindLifetime(log))return;
        _installPath=(delegate* unmanaged<nint,ushort,Vector3*,void>)hooks.InstallAt(
            EmbeddedDriveWindows.InstallPath,(nint)(delegate* unmanaged<nint,ushort,Vector3*,void>)&OnInstallPath,"WCS client path installation");
        _advancePath=(delegate* unmanaged<nint,int>)hooks.InstallAt(
            EmbeddedDriveWindows.AdvancePath,(nint)(delegate* unmanaged<nint,int>)&OnAdvancePath,"WCS client path advance");
        _driveControl=(delegate* unmanaged<nint,Vector3*,uint,ushort,byte,byte,void>)hooks.InstallAt(
            EmbeddedDriveWindows.DriveControl,(nint)(delegate* unmanaged<nint,Vector3*,uint,ushort,byte,byte,void>)&OnDriveControl,"WCS client DriveControl");
        _lifetimeReady=_installPath!=null&&_advancePath!=null&&_driveControl!=null;
        log.Info(_lifetimeReady?"[wcs-lifetime] enabled observation only":"[wcs-lifetime] incomplete hooks; observation disabled");
        if(_lifetimeReady)InstallDelivery(log,hooks);
    }

    private static void WatchLifetime(nint actor,nint area,bool active,bool drain=false)
    {
        long epoch=StableControllerEpoch();
        bool same=_watchSerial>0&&epoch>0&&epoch==_watchEpoch&&
            actor==_watchedActor&&area==_watchedArea;
        bool keep=_lifetimeReady&&epoch>0&&actor!=0&&area!=0&&
            NativePathFence.KeepWatch(active,drain,same);
        if(!keep||!same)
        {
            _pathLifetime.Retire();
            _releasePrediction=default;
            _watchSerial=keep?Interlocked.Increment(ref _lifetimeSerial):0;
            _watchEpoch=keep?epoch:0;
        }
        // Draining tracks the existing local path, not a fresh drive or
        // a retained wire association. Never extend the caller's grace.
        if(!active||!keep||!same)Volatile.Write(ref _wire,null);
        _watchedActor=keep?actor:0;
        _watchedArea=keep?area:0;
    }

    internal static NativePathFence CapturePathFence(nint actor,nint area)
    {
        if(!_lifetimeReady||!_deliveryReady||_watchSerial<=0||
            actor==0||area==0||actor!=_watchedActor||area!=_watchedArea||
            _watchEpoch!=StableControllerEpoch())return default;
        return new(_watchSerial,_watchEpoch,_pathLifetime.Mutation,_pathWriterDepth!=0);
    }

    [UnmanagedCallersOnly]
    private static void OnInstallPath(nint actor,ushort count,Vector3* points)
        =>InstallObservedPath(actor,count,points);

    private static void InstallObservedPath(nint actor,ushort count,Vector3* points)
    {
        bool watch=_lifetimeReady&&actor!=0&&actor==_watchedActor;
        long serial=watch?Interlocked.Increment(ref _lifetimeSerial):0;
        long scope=_watchSerial;
        if(!watch){_installPath(actor,count,points);return;}
        ReleaseWallGuard.RevokeRc3Window();
        _rc3Prediction=default;
        _releasePrediction=default;
        if(_releasePredicting)++_releaseInstallCount;
        _pathLifetime.Begin(serial);
        _pathWriterDepth++;
        try{_installPath(actor,count,points);}
        finally{_pathWriterDepth--;}
        if(scope!=_watchSerial)return;
        try
        {
            // Reacquire current local identity before reading native state.
            bool same=actor==_watchedActor&&_watchEpoch==StableControllerEpoch()&&
                CameraService.PlayerCreature()==actor&&new CNWCObject(actor).AreaPtr==_watchedArea;
            if(!same){_pathLifetime.InvalidateObservation();return;}
            var c=new CNWCCreature(actor);
            bool observed=count>0&&c.WaypointCount==count&&c.Waypoints!=0&&c.WaypointCursor==c.Waypoints;
            bool completed=_pathLifetime.Complete(serial,observed);
            if(AuditAvailable)Audit($"event=path_install generation={serial} input={_client.Input.Serial} count_requested={count} count_actual={c.WaypointCount} path={c.Waypoints:x} cursor={c.WaypointCursor:x} observed={completed}");
        }
        catch(Exception){_pathLifetime.InvalidateObservation();}
    }

    [UnmanagedCallersOnly]
    private static int OnAdvancePath(nint actor)
    {
        bool watch=_lifetimeReady&&actor!=0&&actor==_watchedActor;
        if(!watch)return _advancePath(actor);
        ReleaseWallGuard.RevokeRc3Window();
        _rc3Prediction=default;
        long generation=_pathLifetime.Generation,scope=_watchSerial;
        int result;
        _pathWriterDepth++;
        try{result=_advancePath(actor);}
        finally{_pathWriterDepth--;}
        if(scope==_watchSerial&&result!=0)
            _pathLifetime.Advanced(Interlocked.Increment(ref _lifetimeSerial));
        if(AuditAvailable)
            try{Audit($"event=path_advance generation={generation} current={_pathLifetime.Generation} input={_client.Input.Serial} native={result}");}
            catch(Exception){/* Observation only. */}
        return result;
    }

    [UnmanagedCallersOnly]
    private static void OnDriveControl(nint message,Vector3* position,uint area,ushort heading,byte sequence,byte flags)
    {
        try
        {
            var scope=_client;
            if(_lifetimeReady&&scope.Input.Active&&scope.Actor==_watchedActor&&scope.Area==_watchedArea&&
                scope.Area!=0&&new CNWCArea(scope.Area).Id==area&&CameraService.PlayerCreature()==scope.Actor)
            {
                var wire=new NativeWireAttempt(Interlocked.Increment(ref _lifetimeSerial),scope.Input.Serial,
                    new CNWCObject(scope.Actor).Id,area,sequence,flags,Environment.TickCount64);
                Volatile.Write(ref _wire,new WirePublication(wire,StableControllerEpoch()));
                if(AuditAvailable)Audit($"event=drive_control_attempt serial={wire.Serial} input={wire.Input} actor={wire.Actor:x8} area={area:x8} sequence={sequence} flags={flags} heading={heading}");
            }
            else if(_lifetimeReady)Volatile.Write(ref _wire,null);
        }
        catch(Exception){Volatile.Write(ref _wire,null);}
        ObserveCommandAttempt(area,heading,sequence,flags);
        _driveControl(message,position,area,heading,sequence,flags);
    }

    private static void ObserveHostSequence(nint action,long host,uint clientActor,uint clientArea)
    {
        if(!_lifetimeReady||!AuditAvailable)return;
        try
        {
            // AIActionDrive's verified action+50 read. The native action is
            // live at entry; never retain/dereference it after the call.
            int sequence=new CNWSDriveAction(action).Sequence;
            var wire=Volatile.Read(ref _wire);
            bool candidate=wire!=null&&(!_deliveryReady||
                (wire.ControllerEpoch>0&&wire.ControllerEpoch==StableControllerEpoch()))&&
                wire.Attempt.Candidate(clientActor,clientArea,sequence,Environment.TickCount64,LeaseMs);
            Audit($"event=host_wire host={host} action={action:x} sequence={sequence} candidate={(candidate?wire!.Attempt.Serial:0)}");
        }
        catch(Exception){/* Observation only. */}
    }
}
#endif
