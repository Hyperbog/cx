#if CX_CAMERA_MOTION_REVIEW
using System;
using System.Runtime.InteropServices;
using System.Threading;
using CX.Framework;

namespace CX.Services.WorldCollision;

public sealed unsafe partial class EmbeddedHostDriveTrace
{
    private static delegate* unmanaged<nint,void> _rc3UpdateLoop;
    private static delegate* unmanaged<nint,int> _rc3ClientLoop,_rc3ServerLoop;
    private static bool _rc3ScheduleReady;
    private static long _rc3ScheduleEpoch;
    private static int _rc3ActiveUpdates,_rc3ActiveLoops;
    [ThreadStatic] private static Rc3ScheduleState _rc3Schedule;
    [ThreadStatic] private static int _rc3UpdateDepth;

    private static bool InstallRc3Schedule(ExtenderLog log,HookService hooks)
    {
        if(!EmbeddedDriveWindows.BindRc3Schedule(log))return false;
        _rc3UpdateLoop=(delegate* unmanaged<nint,void>)hooks.InstallAt(EmbeddedDriveWindows.Rc3Update,
            (nint)(delegate* unmanaged<nint,void>)&OnRc3UpdateLoop,"RC3 main Update ownership");
        _rc3ClientLoop=(delegate* unmanaged<nint,int>)hooks.InstallAt(EmbeddedDriveWindows.Rc3ClientLoop,
            (nint)(delegate* unmanaged<nint,int>)&OnRc3ClientLoop,"RC3 client loop ownership");
        _rc3ServerLoop=(delegate* unmanaged<nint,int>)hooks.InstallAt(EmbeddedDriveWindows.Rc3ServerLoop,
            (nint)(delegate* unmanaged<nint,int>)&OnRc3ServerLoop,"RC3 server loop ownership");
        _rc3ScheduleReady=_rc3UpdateLoop!=null&&_rc3ClientLoop!=null&&_rc3ServerLoop!=null;
        log.Info(_rc3ScheduleReady?"[efp-rc3] exact Update/client/server scope prepared":"[efp-rc3] scheduler incomplete; host veto unavailable");
        return _rc3ScheduleReady;
    }

    private static bool Rc3ScheduleCurrent(long token,bool client)
        =>_rc3ScheduleReady&&_rc3UpdateDepth==1&&Volatile.Read(ref _rc3ActiveLoops)==1&&
            _rc3Schedule.Current(token,Interlocked.Read(ref _rc3ScheduleEpoch),
                Volatile.Read(ref _rc3ActiveUpdates),client)&&
            Volatile.Read(ref _rc3ActiveLoops)==1&&Interlocked.Read(ref _rc3ScheduleEpoch)==token;
    internal static long Rc3ClientSchedule=>Rc3ScheduleCurrent(_rc3Schedule.Token,true)?_rc3Schedule.Token:0;
    internal static bool Rc3HostSchedule(long token)=>Rc3ScheduleCurrent(token,false);

    [UnmanagedCallersOnly]
    private static void OnRc3UpdateLoop(nint data)
    {
        if(!_rc3ScheduleReady){_rc3UpdateLoop(data);return;}
        // Never lock or marshal the engine. Overlap invalidates both scopes;
        // the original native call always runs once on its original thread.
        int active=Interlocked.Increment(ref _rc3ActiveUpdates);
        long token=Interlocked.Increment(ref _rc3ScheduleEpoch);
        ++_rc3UpdateDepth;
        if(_rc3UpdateDepth==1&&active==1&&Volatile.Read(ref _rc3ActiveLoops)==0)_rc3Schedule.Begin(token);
        else _rc3Schedule.Poison();
        try{_rc3UpdateLoop(data);}
        finally
        {
            _rc3Schedule.Poison();
            --_rc3UpdateDepth;
            Interlocked.Decrement(ref _rc3ActiveUpdates);
            if(_rc3UpdateDepth==0)FlushRc3Qualification();
        }
    }
    [UnmanagedCallersOnly]
    private static int OnRc3ClientLoop(nint app)=>Rc3Loop(app,true);
    [UnmanagedCallersOnly]
    private static int OnRc3ServerLoop(nint app)=>Rc3Loop(app,false);
    private static int Rc3Loop(nint app,bool client)
    {
        if(!_rc3ScheduleReady)return client?_rc3ClientLoop(app):_rc3ServerLoop(app);
        int loops=Interlocked.Increment(ref _rc3ActiveLoops);
        bool entered=loops==1&&_rc3UpdateDepth==1&&_rc3Schedule.Enter(client);
        if(!entered)
        {
            _rc3Schedule.Poison();
            // An alternate loop (including UpdateScreen), nested loop, or
            // foreign thread invalidates an in-flight ordinary Update.
            Interlocked.Increment(ref _rc3ScheduleEpoch);
        }
        try{return client?_rc3ClientLoop(app):_rc3ServerLoop(app);}
        finally
        {
            if(entered)_rc3Schedule.Leave(client);
            Interlocked.Decrement(ref _rc3ActiveLoops);
        }
    }
}
#endif
