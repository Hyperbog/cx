#if CX_CAMERA_MOTION_REVIEW
using System;
using CX.Engine;
using CX.Framework;
using CX.Services.Camera;

namespace CX.Services.WorldCollision;

public sealed unsafe partial class EmbeddedHostDriveTrace
{
    [ThreadStatic] private static CoordinatedDriveReview _coordinated;
    [ThreadStatic] private static CoordinatedKey _coordKey;
    private static int _coordRows;
    private const int CoordLimit=512;
    private static void CoordLog(string detail)
    {
        try
        {
            if(System.Threading.Interlocked.Increment(ref _coordRows)<=CoordLimit)
                _log?.Info($"[wcs-coordinated] tick={System.Diagnostics.Stopwatch.GetTimestamp()} thread={Environment.CurrentManagedThreadId} {detail}");
        }
        catch(Exception){/* Observation only. */}
    }
    private static void RevokeCoordinated(){_coordinated.Revoke();_coordKey=default;}
    private static void BeginCoordinated(nint actor,nint area,uint actorId,uint areaId,
        DriveInputAssociation input,bool filteredStop)
    {
        try
        {
            long epoch=_deliveryReady?StableControllerEpoch():0;
            var key=new CoordinatedKey(actorId,areaId,actor,area,epoch);
            var intent=filteredStop&&!input.Held?CoordinatedIntent.FilteredStop:
                input.Active?CoordinatedIntent.Active:CoordinatedIntent.Released;
            if(!_coordinated.Input(key,input.Serial,intent)){RevokeCoordinated();return;}
            _coordKey=key;
            if(_coordRows<CoordLimit)CoordLog($"event=input input={input.Serial} actor={actorId:x8} area={areaId:x8} epoch={epoch} intent={intent} legacy={_coordinated.State.Legacy} blockers={_coordinated.State.Blockers}");
        }
        catch(Exception){RevokeCoordinated();}
    }
    private static bool CurrentCoordinated(nint actor,nint area)
    {
        if(!_coordKey.Valid||actor!=_coordKey.ActorAddress||area!=_coordKey.AreaAddress||
            !_deliveryReady||_coordKey.ControllerEpoch!=StableControllerEpoch())return false;
        // Reacquire the current player and area before reading their fields.
        return CameraService.PlayerCreature()==actor&&new CNWCObject(actor).AreaPtr==area&&
            new CNWCObject(actor).Id==_coordKey.Actor&&new CNWCArea(area).Id==_coordKey.Area;
    }
    private static void SampleCoordinatedClient()
    {
        try
        {
            if(!_coordKey.Valid)return;
            var scope=_client;
            if(!CurrentCoordinated(scope.Actor,scope.Area)||scope.Input.Serial!=_coordinated.State.Input)
            {RevokeCoordinated();return;}
            var c=new CNWCCreature(scope.Actor);
            var o=new CNWCObject(scope.Actor);
            WalkBoundary sample=new(o.Position,c.DesiredPos,(long)c.WaypointCount,c.Waypoints,
                c.WaypointCursor,c.Driving,c.PathFromServer,(long)c.CorrectionMs);
            if(_coordinated.Sample(_coordKey,sample,o.Animation)&&_coordRows<CoordLimit)
                CoordLog($"event=client_readback input={scope.Input.Serial} phase={_coordinated.State.Phase} actual={sample.Actual} desired={sample.Desired} count={sample.Count} driving={sample.Driving} server={sample.Server} correction={sample.Correction} animation={o.Animation}");
        }
        catch(Exception){RevokeCoordinated();}
    }
    internal static void NoteCoordinatedWalk(nint actor,nint area,in WalkBoundary before,
        in WalkBoundary prepared,in WalkBoundary native,in WalkBoundary final)
    {
        try
        {
            if(!_coordKey.Valid)return;
            if(!CurrentCoordinated(actor,area)){RevokeCoordinated();return;}
            var e=NativeWalkBoundary.Compare(before,prepared,native,final);
            bool desiredEdited=native.Desired!=final.Desired;
            int animation=new CNWCObject(actor).Animation;
            if(_coordinated.Sample(_coordKey,final,animation,e,desiredEdited)&&_coordRows<CoordLimit)
                CoordLog($"event=walk_readback input={_coordinated.State.Input} phase={_coordinated.State.Phase} evidence={e} desired_edited={desiredEdited} actual={final.Actual} count={final.Count} driving={final.Driving} correction={final.Correction} animation={animation}");
        }
        catch(Exception){RevokeCoordinated();}
    }
}
#endif
