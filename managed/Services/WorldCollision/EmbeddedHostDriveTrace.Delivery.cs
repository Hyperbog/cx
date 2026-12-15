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
    private static delegate* unmanaged<nint,nint,int> _receiveDrive;
    private static delegate* unmanaged<nint,ushort,Vector3*,int,int,int,int,int> _addDrive;
    private static delegate* unmanaged<nint,nint,void> _setPlayer;
    private static bool _deliveryReady;
    private static long _controllerEpoch=1;
    private static int _controllerChanges;
    [ThreadStatic] private static HostReceiveObservation _receive;
    [ThreadStatic] private static ClientArea? _receiveClient;

    private static long StableControllerEpoch()
    {
        long e=Interlocked.Read(ref _controllerEpoch);
        return e>0&&Volatile.Read(ref _controllerChanges)==0&&
            e==Interlocked.Read(ref _controllerEpoch)?e:0;
    }

    private static void InstallDelivery(ExtenderLog log,HookService hooks)
    {
        if(!EmbeddedDriveWindows.BindDelivery(log))return;
        _receiveDrive=(delegate* unmanaged<nint,nint,int>)hooks.InstallAt(
            EmbeddedDriveWindows.ReceiveDriveControl,(nint)(delegate* unmanaged<nint,nint,int>)&OnReceiveDrive,"WCS host DriveControl receive");
        _addDrive=(delegate* unmanaged<nint,ushort,Vector3*,int,int,int,int,int>)hooks.InstallAt(
            EmbeddedDriveWindows.AddDriveAction,(nint)(delegate* unmanaged<nint,ushort,Vector3*,int,int,int,int,int>)&OnAddDrive,"WCS host AddDriveAction");
        _setPlayer=(delegate* unmanaged<nint,nint,void>)hooks.InstallAt(
            EmbeddedDriveWindows.SetPlayerGameObject,(nint)(delegate* unmanaged<nint,nint,void>)&OnSetPlayer,"WCS host controller binding");
        _deliveryReady=_receiveDrive!=null&&_addDrive!=null&&_setPlayer!=null;
        log.Info(_deliveryReady?"[wcs-delivery] enabled observation only":"[wcs-delivery] incomplete hooks; observation disabled");
        if(_deliveryReady)InstallQueueInsertion(log,hooks);
    }

    [UnmanagedCallersOnly]
    private static void OnSetPlayer(nint player,nint obj)
    {
        if(!_deliveryReady){_setPlayer(player,obj);return;}
        // Global conservative revocation, including same-ID assignments.
        // No pointer retained or dereferenced after native mutation.
        Interlocked.Increment(ref _controllerChanges);
        ReleaseWallGuard.RevokeRc3Window();
        Volatile.Write(ref _rc3Completion,null);
        long begin=Interlocked.Increment(ref _controllerEpoch);
        Volatile.Write(ref _wire,null);
        try{_setPlayer(player,obj);}
        finally
        {
            Volatile.Write(ref _wire,null);
            long end=Interlocked.Increment(ref _controllerEpoch);
            Interlocked.Decrement(ref _controllerChanges);
            if(AuditAvailable)
                try{Audit($"event=controller_binding before_epoch={begin} after_epoch={end} player={player:x} object={obj:x}");}
                catch(Exception){/* Observation only. */}
        }
    }

    [UnmanagedCallersOnly]
    private static int OnReceiveDrive(nint message,nint player)
    {
        InvalidateReleaseAbort();
        if(_queueCall!=null)_queueCall.Invalid=true;
        var previous=_receive;
        var previousClient=_receiveClient;
        _receive=default;_receiveClient=null;
        try
        {
            try
            {
                var local=Volatile.Read(ref _area);
                long epoch=StableControllerEpoch();
                if(_deliveryReady&&AuditAvailable&&epoch>0&&message!=0&&player!=0&&local!=null&&
                    SinglePlayer()&&Environment.TickCount64-local.Tick>=0&&Environment.TickCount64-local.Tick<LeaseMs)
                {
                    nint actor=EmbeddedDriveWindows.GetPlayerObject(player);
                    if(actor!=0)
                    {
                        uint id=new CNWSObject(actor).Id;
                        nint area=EmbeddedDriveWindows.GetObjectArea(actor);
                        if(area!=0&&MatchesArea(id,local.ActorId,ImageNames.ServerIdBit)&&
                            MatchesArea(new CNWSArea(area).Id,local.Id,ImageNames.ServerIdBit)&&
                            EmbeddedDriveWindows.FindController(EmbeddedDriveWindows.Server,id)==player&&
                            epoch==StableControllerEpoch())
                        {
                            _receive=new HostReceiveObservation{Serial=Interlocked.Increment(ref _lifetimeSerial),Epoch=epoch,Actor=actor};
                            _receiveClient=local;
                            Audit($"event=drive_receive_enter receive={_receive.Serial} epoch={epoch} actor={id:x8} input_candidate={local.Input.Serial}");
                        }
                    }
                }
            }
            catch(Exception){_receive=default;_receiveClient=null;}
            int native=_receiveDrive(message,player);
            if(_receive.Serial>0&&AuditAvailable)
                try{Audit($"event=drive_receive_leave receive={_receive.Serial} native={native} action_calls={_receive.Calls} epoch_stable={_receive.Epoch==StableControllerEpoch()}");}
                catch(Exception){/* Observation only. */}
            return native;
        }
        finally{_receive=previous;_receiveClient=previousClient;}
    }

    [UnmanagedCallersOnly]
    private static int OnAddDrive(nint actor,ushort group,Vector3* point,int heading,int sequence,int flags,int count)
    {
        InvalidateReleaseAbort();
        long epoch=StableControllerEpoch();
        bool observed=_deliveryReady&&_receive.EnterAction(actor,epoch);
        long receive=observed?_receive.Serial:0;
        long candidate=0;
        if(observed)
            try
            {
                var local=_receiveClient;
                var wire=Volatile.Read(ref _wire);
                if(local!=null&&wire!=null&&wire.ControllerEpoch==epoch&&
                    wire.Attempt.Candidate(local.ActorId,local.Id,sequence,Environment.TickCount64,LeaseMs)&&
                    wire.Attempt.Flags==flags)candidate=wire.Attempt.Serial;
                if(AuditAvailable)Audit($"event=drive_action_enter receive={receive} epoch={epoch} group={group} sequence={sequence} flags={flags} heading={heading} count={count} wire_candidate={candidate}");
            }
            catch(Exception){/* Observation only. */}
        int native=QueueObservedAddDrive(actor,group,point,heading,sequence,flags,count,observed,receive,epoch);
        if(observed&&AuditAvailable)
            try{Audit($"event=drive_action_leave receive={receive} native={native} epoch_stable={epoch==StableControllerEpoch()}");}
            catch(Exception){/* Observation only. */}
        return native;
    }
}
#endif
