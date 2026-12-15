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
    // Isolated restart-only prototype; never changes an installed RC2 config.
    internal static readonly Knob<bool> Rc3HostWall=ReleaseMovementGroup.Toggle("hostwall",
        "RC3 prospective host wall veto",false,Tier.ChatOnly,Effect.Restart,
        help:"Unqualified same-thread single-player positive-contact veto. Requires hoststop and wallstop.");
    private static bool _rc3Ready;
    private static delegate* unmanaged<nint,float,float,float,float,nint,int,int,uint*,int,int> _rc3Line;
    [ThreadStatic] private static Rc3StepScope? _rc3Step;
    private static int _rc3Refusals;
    internal static long Rc3ContactEpoch=>_rc3Ready?StableControllerEpoch():0;

    // No pointer here survives its enclosing synchronous AI/drive call.
    private sealed class Rc3StepScope(HostDrive drive,Vector3 root,nint path,nint points,ReleaseAbortHead head,long mutation)
    {
        internal readonly HostDrive Drive=drive;
        internal readonly Vector3 Root=root;
        internal readonly nint Path=path,Points=points;
        internal readonly ReleaseAbortHead Head=head;
        internal readonly long Mutation=mutation;
        internal bool Seen;
    }

    private static void InstallRc3HostStep(ExtenderLog log,HookService hooks)
    {
        if(!Rc3HostWall.Boot)return;
        if(_releaseStopReady&&ReleaseWallStop.Boot&&EmbeddedDriveWindows.BindRc3HostStep(log))
            _rc3Line=(delegate* unmanaged<nint,float,float,float,float,nint,int,int,uint*,int,int>)
                hooks.InstallAt(EmbeddedDriveWindows.Rc3HostStepLine,
                (nint)(delegate* unmanaged<nint,float,float,float,float,nint,int,int,uint*,int,int>)&OnRc3HostStepLine,
                "RC3 host prospective NoCreaturesOnLine");
        _rc3Ready=_rc3Line!=null;
        log.Info(_rc3Ready?"[efp-rc3] restricted host step gate prepared":"[efp-rc3] host step unavailable");
    }

    private static bool Rc3Owner(HostDrive d,Vector3 root)
    {
        var local=d.Local;long now=Environment.TickCount64;
        if(!_rc3Ready||!WallGuardReady||local==null||!d.Input.Active||d.Actor==0||d.Area==0||
            d.Action==0||d.Controller==0||local.Thread!=Environment.CurrentManagedThreadId||
            local.ControllerEpoch<=0||local.ControllerEpoch!=StableControllerEpoch()||
            !ReferenceEquals(Volatile.Read(ref _area),local)||now<local.Tick||now-local.Tick>=LeaseMs||
            !SinglePlayer()||!FiniteWallFace.Finite(root))return false;
        var actor=new CNWSObject(d.Actor);
        nint server=EmbeddedDriveWindows.Server;
        return server!=0&&EmbeddedDriveWindows.GetPlayerObject(d.Controller)==d.Actor&&
            EmbeddedDriveWindows.FindController(server,actor.Id)==d.Controller&&
            MatchesArea(actor.Id,local.ActorId,ImageNames.ServerIdBit)&&
            EmbeddedDriveWindows.GetObjectArea(d.Actor)==d.Area&&
            MatchesArea(new CNWSArea(d.Area).Id,local.Id,ImageNames.ServerIdBit)&&
            actor.Position==root&&EmbeddedDriveWindows.Rc3HostStepAreaMatches(d.Area);
    }

    private static bool Rc3Head(HostDrive d,out ReleaseAbortHead head)
        =>HostQueueCopyReader.TryAbortHead(d.Actor,_abortLayout,EngineLayout.HostDriveActionSequence,
            EngineLayout.HostDriveActionRemaining,EngineLayout.HostDriveActionRebuild,out head)&&head.Action==d.Action;

    private static Rc3StepScope? CaptureRc3Step(HostDrive d,nint actor,Vector3 root)
    {
        try
        {
            if(d.Actor!=actor||!Rc3Owner(d,root)||!Rc3Head(d,out var head))return null;
            var path=new CNWSCreature(actor).DrivePath;
            if(path.IsNull||path.WaypointComponents!=2||path.Waypoints==0||path.Sequence!=head.Sequence)return null;
            return new(d,root,path.Ptr,path.Waypoints,head,Interlocked.Read(ref _releaseHostMutation));
        }
        catch(Exception){return null;}
    }

    private static bool Rc3Current(Rc3StepScope s)
    {
        var d=s.Drive;
        if(s.Mutation!=Interlocked.Read(ref _releaseHostMutation)||!Rc3Owner(d,s.Root)||
            !Rc3Head(d,out var head)||head!=s.Head)return false;
        var path=new CNWSCreature(d.Actor).DrivePath;
        return !path.IsNull&&path.Ptr==s.Path&&path.Waypoints==s.Points&&
            path.WaypointComponents==2&&path.Sequence==s.Head.Sequence;
    }

    [UnmanagedCallersOnly]
    private static int OnRc3HostStepLine(nint area,float x,float y,float endX,float endY,
        nint path,int a,int b,uint* blocker,int c)
    {
        var s=_rc3Step;
        // Verified ordinary DriveUpdateLocation call shape: flags 1,0,null,0.
        // Consume the first eligible call; recursive native work sees no scope.
        bool candidate=s!=null&&!s.Seen&&s.Drive.Area==area&&s.Path==path&&a==1&&b==0&&blocker==null&&c==0;
        if(s!=null)s.Seen=true;
        _rc3Step=null;
        int native;
        try{native=_rc3Line(area,x,y,endX,endY,path,a,b,blocker,c);}
        finally{_rc3Step=s;}
        if(!candidate||native!=1||s==null)return native;
        try
        {
            if(!Rc3Current(s)||!Rc3HostStepPolicy.Chord(s.Root,x,y,endX,endY,out var delta))return native;
            var local=s.Drive.Local;
            var facing=EmbeddedDriveWindows.Rc3HostFacing(s.Drive.Actor);
            if(!ReleaseWallGuard.TryRc3Contact(local.ActorId,local.Id,local.ControllerEpoch,s.Root,facing,delta,
                out var contact)||contact==null||!Rc3Current(s))return native;
            // The native line is XY-only. Query the same host height routine
            // used before SetPosition, only for an otherwise matched witness.
            // It may initialize a native tile cache; no movement is trialled.
            Vector3 start=s.Root,end=new(endX,endY,s.Root.Z);
            float z0=EmbeddedDriveWindows.Rc3FloorHeight(area,&start);
            float z1=EmbeddedDriveWindows.Rc3FloorHeight(area,&end);
            if(!Rc3HostStepPolicy.Refuse(native,s.Root,z0,z1,Rc3Current(s)&&
                EmbeddedDriveWindows.Rc3HostFacing(s.Drive.Actor)==facing,ReleaseWallGuard.CurrentRc3Contact(contact)))return native;
            // The caller's verified zero branch returns native DriveRefused.
            // No root, waypoint, cache-retirement, action or replication write.
            if(Interlocked.Increment(ref _rc3Refusals)<=32)
                try{_log?.Info($"[efp-rc3] host_contact_refused host={s.Drive.Sequence} root={s.Root} delta={delta} sample={contact.Sample}");}
                catch(Exception){}
            return 0;
        }
        catch(Exception){return native;}
    }
}
#endif
