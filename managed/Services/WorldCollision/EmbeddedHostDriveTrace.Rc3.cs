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
    private static int _rc3Refusals,_rc3CrossThreadCandidates,_rc3PredictionConflicts;
    [ThreadStatic] private static Rc3RefusalReceipt? _rc3Veto;
    [ThreadStatic] private static Rc3PredictionStamp _rc3Prediction;
    private static Rc3RefusalReceipt? _rc3Completion;
    internal static bool Rc3WindowEnabled=>_rc3Ready;
    internal static void PublishRc3ClientWindow()
    {
        if(!_rc3Ready)return;
        var l=Volatile.Read(ref _area);var c=_client;
        if(l==null||!c.Input.Active||l.Input!=c.Input||l.Thread!=Environment.CurrentManagedThreadId||
            l.ControllerEpoch!=StableControllerEpoch())return;
        ReleaseWallGuard.PublishRc3Window(l.ActorId,l.Id,l.ControllerEpoch,l.Input.Serial);
    }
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
            d.Action==0||d.Controller==0||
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
            var state=ReleaseWallGuard.Rc3Read();var window=state.Window;
            bool copied=window!=null&&window.Matches(local.ActorId,local.Id,local.ControllerEpoch,
                local.Input.Serial,Environment.TickCount64,s.Root,facing)&&window.Impact(delta,true)&&
                ReleaseWallGuard.Rc3Current(state)&&Rc3Current(s);
            if(local.Thread!=Environment.CurrentManagedThreadId)
            {
                // Real host chord evaluated against an immutable source copy.
                // Writer coverage is not yet complete; never veto on this alone.
                if(copied&&Interlocked.Increment(ref _rc3CrossThreadCandidates)<=16)
                    try{_log?.Info($"[efp-rc3] cross_thread_contact_candidate host={s.Drive.Sequence} input={local.Input.Serial} authority=false");}catch(Exception){}
                return native;
            }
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
            if(copied&&window!=null&&ReferenceEquals(window.Receipt,contact)&&ReleaseWallGuard.Rc3Current(state))
                _rc3Veto=new(local.Input.Serial,local.ControllerEpoch,s.Mutation,s.Drive.Sequence,Environment.TickCount64,
                    local.ActorId,local.Id,s.Root,delta,window);
            return 0;
        }
        catch(Exception){return native;}
    }

    private static void CompleteRc3Refusal(HostDrive d,uint result,Vector3 root)
    {
        var v=_rc3Veto;
        if(v==null||v.HostCall!=d.Sequence||result!=EmbeddedDriveWindows.DriveRefused||v.Root!=root)return;
        try
        {
            if(v.Mutation==Interlocked.Read(ref _releaseHostMutation)&&Rc3Owner(d,root)&&
                v.Contact.Matches(d.Local.ActorId,d.Local.Id,d.Local.ControllerEpoch,d.Input.Serial,
                    Environment.TickCount64,root,EmbeddedDriveWindows.Rc3HostFacing(d.Actor)))
                Volatile.Write(ref _rc3Completion,v);
        }
        catch(Exception){/* No completion without native readback. */}
    }

    private static Rc3PredictionStamp Rc3Stamp(ClientArea l,ReleaseLocalPrediction p,Vector3 root)
        =>new(l.Input.Serial,l.ControllerEpoch,p.Watch,p.Generation,l.ActorId,l.Id,root,p.First,p.Second,p.Count);

    internal static void ObserveRc3Prediction(nint actor,nint area)
    {
        if(!_rc3Ready||!_rc3Prediction.Valid)return;
        var l=Volatile.Read(ref _area);var v=Volatile.Read(ref _rc3Completion);
        try
        {
            if(l==null||v==null||!l.Input.Active||l.Thread!=Environment.CurrentManagedThreadId||
                l.ControllerEpoch!=StableControllerEpoch()||actor==0||area==0||
                new CNWCObject(actor).Id!=l.ActorId||new CNWCArea(area).Id!=l.Id||
                !ReadLocalPrediction(actor,area,CapturePathFence(actor,area),out var live)||
                new CNWCCreature(actor).WaypointCursor!=live.Buffer)return;
            var root=new CNWCObject(actor).Position;
            if(new CNWCCreature(actor).DesiredPos!=root||!v.Matches(_rc3Prediction,Rc3Stamp(l,live,root),
                Interlocked.Read(ref _releaseHostMutation),Environment.TickCount64)||
                !ReferenceEquals(Volatile.Read(ref _area),l)||!ReferenceEquals(Volatile.Read(ref _rc3Completion),v))return;
            if(v.PredictionConflicts(_rc3Prediction)&&Interlocked.Increment(ref _rc3PredictionConflicts)<=16)
                _log?.Info($"[efp-rc3] confirmed_host_prediction_conflict host={v.HostCall} input={v.Input} generation={live.Generation} native_path_unchanged=true");
        }
        catch(Exception){/* No path write, including on failure. */}
    }
}
#endif
