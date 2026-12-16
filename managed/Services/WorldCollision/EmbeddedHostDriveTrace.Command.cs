#if CX_CAMERA_MOTION_REVIEW
using System;
using System.Threading;
using CX.Engine;
using CX.Services.Camera;

namespace CX.Services.WorldCollision;

public sealed unsafe partial class EmbeddedHostDriveTrace
{
    [ThreadStatic] private static NativeCommandBoundary _commandBoundary;
    private static int _commandRows;
    private const int CommandRows=128;
    private static void CommandLog(string detail)
    {
        try
        {
            if(Interlocked.Increment(ref _commandRows)<=CommandRows)
                _log?.Info($"[wcs-command-boundary] thread={Environment.CurrentManagedThreadId} {detail}");
        }
        catch(Exception){/* Observer only. */}
    }

    private static NativeCommandStamp ReadCommandStamp(nint expectedApp,uint? wireArea=null)
    {
        var scope=_client;
        if(!_lifetimeReady||!_deliveryReady||!_coordKey.Valid||
            scope.Input.Serial!=_coordinated.State.Input||
            (wireArea.HasValue&&wireArea.Value!=_coordKey.Area)||
            !CurrentCoordinated(scope.Actor,scope.Area))return default;
        nint outer=CameraService.App();
        if(outer==0)return default;
        nint app=new CClientExoApp(outer).Internal.Ptr;
        if(app==0||(expectedApp!=0&&expectedApp!=app))return default;
        var client=new CClientExoAppInternal(app);
        var c=new CNWCCreature(scope.Actor);var o=new CNWCObject(scope.Actor);
        var fence=CapturePathFence(scope.Actor,scope.Area);
        var walk=new WalkBoundary(o.Position,c.DesiredPos,(long)c.WaypointCount,c.Waypoints,
            c.WaypointCursor,c.Driving,c.PathFromServer,(long)c.CorrectionMs);
        if(_coordKey.ControllerEpoch!=StableControllerEpoch())return default;
        return new(_coordKey,scope.Input.Serial,app,Environment.CurrentManagedThreadId,
            _coordinated.State.Intent,CameraDriveService.DriveTraceMask(client),fence,walk);
    }

    internal static long BeginCommandBoundary(nint app,long beforeSend)
    {
        _commandBoundary=default; // nested/unscoped call revokes outer association
        if(Volatile.Read(ref _commandRows)>=CommandRows)return 0;
        try
        {
            var stamp=ReadCommandStamp(app);
            long token=_commandBoundary.Begin(stamp,beforeSend);
            if(token>0)CommandLog($"event=begin input={token} epoch={stamp.Key.ControllerEpoch} mask={stamp.Mask} intent={stamp.Intent} watch={stamp.Fence.Watch} mutation={stamp.Fence.Mutation} server={stamp.Walk.Server} correction={stamp.Walk.Correction}");
            return token;
        }
        catch(Exception){_commandBoundary=default;return 0;}
    }

    private static void ObserveCommandAttempt(uint area,ushort heading,byte sequence,byte flags)
    {
        TraceWire(heading,sequence,flags);
        long token=_commandBoundary.Token;
        if(token<=0)return;
        try
        {
            var result=_commandBoundary.Attempt(ReadCommandStamp(0,area));
            CommandLog($"event=pre_transmit input={token} kind={result} area={area:x8} heading={heading} sequence={sequence} flags={flags}");
        }
        catch(Exception){_commandBoundary.Attempt(default);}
    }
    internal static void FinishCommandBoundary(long token,nint app,long afterSend)
    {
        if(token<=0)return;
        try
        {
            var stamp=ReadCommandStamp(app);
            var result=_commandBoundary.Finish(token,stamp,afterSend);
            if(stamp.Identity&&stamp.Input==token)
                _coordinated.RecordCommand(stamp.Key,token,result);
            CommandLog($"event=return input={token} kind={result.Kind} attempts={result.Attempts} matched={result.Matched} last={result.Last} send_stamp_changed={result.SendStampChanged} path_or_walk_changed={result.PathChanged}");
        }
        catch(Exception){_commandBoundary.Cancel(token);}
    }
    internal static void CancelCommandBoundary(long token)=>_commandBoundary.Cancel(token);
}
#endif
