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
    private static bool _rc3Ready;
    private static delegate* unmanaged<nint,float,float,float,float,nint,int,int,uint*,int,int> _rc3Line;
    [ThreadStatic] private static Rc3StepScope? _rc3Step;
    private static int _rc3CrossThreadCandidates,_rc3PredictionConflicts;
    [ThreadStatic] private static Rc3RefusalReceipt? _rc3Veto;
    [ThreadStatic] private static Rc3PredictionStamp _rc3Prediction;
    private static Rc3RefusalReceipt? _rc3Completion;
    internal static bool Rc3WindowEnabled=>_rc3Ready;
    internal static bool Rc3SlideReady=>_rc3Ready&&WallGuardReady&&Rc3ClientSchedule>0&&SinglePlayer();
    internal static void PublishRc3ClientWindow()
    {
        if(!_rc3Ready)return;
        var l=Volatile.Read(ref _area);var c=_client;
        if(l==null||!c.Input.Active||l.Input!=c.Input||l.Thread!=Environment.CurrentManagedThreadId||
            l.ControllerEpoch!=StableControllerEpoch()||l.Schedule<=0||l.Schedule!=Rc3ClientSchedule)return;
        ReleaseWallGuard.PublishRc3Window(l.ActorId,l.Id,l.ControllerEpoch,l.Input.Serial);
    }
    internal static long Rc3ContactEpoch=>_rc3Ready?StableControllerEpoch():0;

    // No pointer here survives its enclosing synchronous AI/drive call.
    private sealed class Rc3StepScope(HostDrive drive,Vector3 root,nint path,nint points,ActiveDriveSample sample,long mutation)
    {
        internal readonly HostDrive Drive=drive;
        internal readonly Vector3 Root=root;
        internal readonly nint Path=path,Points=points;
        internal readonly ActiveDriveSample Sample=sample;
        internal readonly long Mutation=mutation;
        internal bool Seen;
    }

    private static void InstallRc3HostStep(ExtenderLog log,HookService hooks)
    {
        if(!Rc3HostWall.Boot)return;
        if(_releaseStopReady&&ReleaseWallStop.Boot&&EmbeddedDriveWindows.BindRc3HostStep(log)&&InstallRc3Schedule(log,hooks))
            _rc3Line=(delegate* unmanaged<nint,float,float,float,float,nint,int,int,uint*,int,int>)
                hooks.InstallAt(EmbeddedDriveWindows.Rc3HostStepLine,
                (nint)(delegate* unmanaged<nint,float,float,float,float,nint,int,int,uint*,int,int>)&OnRc3HostStepLine,
                "RC3 host prospective NoCreaturesOnLine");
        _rc3Ready=_rc3Line!=null;
        if(_rc3Ready)log.Info(EmbeddedDriveWindows.BindRc3LiveTile(log)?
            "[efp-rc3] live host tile corroboration prepared":"[efp-rc3] live tile binding unavailable; prior receipt only");
        log.Info(_rc3Ready?"[efp-rc3] active action observation only, host veto and reconciliation disabled":"[efp-rc3] host step unavailable");
    }

    // A diagnostic scope may observe the original query. It cannot authorize
    // movement, issue extra native queries or publish a refusal receipt.
    private static bool Rc3EnforcementQualified=>false;
    private static Rc3Metric OwnerStatus(HostDrive d,Vector3 root)
    {
        var local=d.Local;
        if(!_rc3Ready||!_releaseStopReady||!ReleaseWallStop.Boot||!_ready)return Rc3Metric.OwnerDisabled;
        if(local==null||d.Actor==0||d.Area==0||d.Action==0||d.Controller==0)return Rc3Metric.OwnerMissing;
        if(!d.Input.Active)return Rc3Metric.OwnerInactive;
        if(local.ControllerEpoch<=0||local.ControllerEpoch!=StableControllerEpoch())return Rc3Metric.OwnerEpoch;
        if(!ReferenceEquals(Volatile.Read(ref _area),local))return Rc3Metric.OwnerReplaced;
        long now=Environment.TickCount64;
        if(now<local.Tick||now-local.Tick>=LeaseMs)return Rc3Metric.OwnerExpired;
        if(!SinglePlayer())return Rc3Metric.OwnerSession;
        if(!FiniteWallFace.Finite(root))return Rc3Metric.OwnerRoot;
        var actor=new CNWSObject(d.Actor);
        nint server=EmbeddedDriveWindows.Server;
        if(server==0||EmbeddedDriveWindows.GetPlayerObject(d.Controller)!=d.Actor||
            EmbeddedDriveWindows.FindController(server,actor.Id)!=d.Controller)return Rc3Metric.OwnerController;
        if(!MatchesArea(actor.Id,local.ActorId,ImageNames.ServerIdBit))return Rc3Metric.OwnerActor;
        if(EmbeddedDriveWindows.GetObjectArea(d.Actor)!=d.Area||
            !MatchesArea(new CNWSArea(d.Area).Id,local.Id,ImageNames.ServerIdBit))return Rc3Metric.OwnerArea;
        if(actor.Position!=root)return Rc3Metric.OwnerRoot;
        return EmbeddedDriveWindows.Rc3HostStepAreaMatches(d.Area)?Rc3Metric.OwnerAccepted:Rc3Metric.OwnerVtable;
    }

    private static bool Rc3Owner(HostDrive d,Vector3 root)=>OwnerStatus(d,root)==Rc3Metric.OwnerAccepted;
    private static ActiveDriveStatus ReadActive(HostDrive d,out ActiveDriveSample sample)
        =>HostQueueCopyReader.ObserveActive(d.Actor,d.Action,_abortLayout,EngineLayout.HostDriveActionSequence,
            EngineLayout.HostDriveActionRemaining,EngineLayout.HostDriveActionRebuild,out sample);

    private static Rc3StepScope? CaptureRc3Step(HostDrive d,nint actor,Vector3 root)
    {
        if(!_rc3Ready)return null;
        Rc3Count(Rc3Metric.HostUpdate);
        static Rc3StepScope? Reject(Rc3Metric why,bool path=false)
        {
            Rc3Count(why);
            Rc3Count(path?Rc3Metric.PathMiss:Rc3Metric.OwnerOrQueueMiss);
            return null;
        }
        try
        {
            long mutation=Interlocked.Read(ref _releaseHostMutation);
            var owner=d.Actor!=actor?Rc3Metric.OwnerActor:OwnerStatus(d,root);
            if(owner!=Rc3Metric.OwnerAccepted)return Reject(owner);
            Rc3Count(owner);
            var status=ReadActive(d,out var sample);
            if(status!=ActiveDriveStatus.Observed)return Reject(status switch
            {
                ActiveDriveStatus.ReadFailed=>Rc3Metric.ActiveReadFailed,
                ActiveDriveStatus.Missing=>Rc3Metric.ActiveMissing,
                ActiveDriveStatus.Different=>Rc3Metric.ActiveDifferent,
                ActiveDriveStatus.WrongType=>Rc3Metric.ActiveWrongType,
                ActiveDriveStatus.BadSequence=>Rc3Metric.ActiveBadSequence,
                ActiveDriveStatus.BadRemaining=>Rc3Metric.ActiveBadRemaining,
                ActiveDriveStatus.Rebuilding=>Rc3Metric.ActiveRebuilding,
                ActiveDriveStatus.Changed=>Rc3Metric.ActiveChanged,
                _=>Rc3Metric.ActiveInvalid
            });
            var path=new CNWSCreature(actor).DrivePath;
            if(path.IsNull)return Reject(Rc3Metric.PathMissing,true);
            if(path.WaypointComponents!=2)return Reject(Rc3Metric.PathShape,true);
            if(path.Waypoints==0)return Reject(Rc3Metric.PathEmpty,true);
            if(path.Sequence!=sample.Sequence)return Reject(Rc3Metric.PathSequence,true);
            var scope=new Rc3StepScope(d,root,path.Ptr,path.Waypoints,sample,mutation);
            if(!Rc3Current(scope))return Reject(Rc3Metric.ScopeChanged);
            Rc3Count(Rc3Metric.StepScope);
            return scope;
        }
        catch(Exception){Rc3Count(Rc3Metric.CaptureFault);Rc3Count(Rc3Metric.Fault);return null;}
    }

    private static bool Rc3Current(Rc3StepScope s)
    {
        var d=s.Drive;
        if(s.Mutation!=Interlocked.Read(ref _releaseHostMutation)||!Rc3Owner(d,s.Root)||
            ReadActive(d,out var sample)!=ActiveDriveStatus.Observed||sample!=s.Sample)return false;
        var path=new CNWSCreature(d.Actor).DrivePath;
        return !path.IsNull&&path.Ptr==s.Path&&path.Waypoints==s.Points&&
            path.WaypointComponents==2&&path.Sequence==s.Sample.Sequence&&
            s.Mutation==Interlocked.Read(ref _releaseHostMutation);
    }

    // Native XY tile traversal is independent of the original path query.
    // Do not reuse its 0 as a general wall result: first require a loaded,
    // unchanged tile/mesh, same floor, positive finite face and clear bracket.
    private readonly record struct Rc3LiveTileProof(int X,int Y,(nint Tile,nint Model,nint Mesh) Identity,
        ReleaseWallGuard.Candidate Candidate);
    private static bool Rc3TileProofCurrent(Rc3StepScope s,Vector3 facing,in Rc3LiveTileProof proof)
        =>Rc3Current(s)&&Rc3HostSchedule(s.Drive.Local.Schedule)&&
            EmbeddedDriveWindows.Rc3HostFacing(s.Drive.Actor)==facing&&
            EmbeddedDriveWindows.Rc3TileIdentity(s.Drive.Area,proof.X,proof.Y,out var current)&&current==proof.Identity&&
            ReleaseWallGuard.CurrentRc3LiveCandidate(proof.Candidate,s.Drive.Local.ControllerEpoch,s.Drive.Local.Schedule);
    private static bool TryRc3LiveHostContact(Rc3StepScope s,Vector3 facing,Vector2 delta,
        out Rc3ContactReceipt? contact,out Rc3LiveTileProof proof)
    {
        contact=null;proof=default;
        var l=s.Drive.Local;
        Rc3Count(Rc3Metric.LiveAttempt);
        if(EmbeddedDriveWindows.Rc3TileLine==null||l.Thread!=Environment.CurrentManagedThreadId||
            !Rc3HostSchedule(l.Schedule)||!Rc3Current(s))return false;
        if(!ReleaseWallGuard.TryRc3LiveCandidate(l.ActorId,l.Id,l.ControllerEpoch,l.Schedule,s.Root,facing,delta,_log,out var candidate))return false;
        Rc3Count(Rc3Metric.GeometryContact);
        if(!Rc3HostStepPolicy.TileBracket(s.Root,delta,candidate.Bracket,out int x,out int y)||
            !EmbeddedDriveWindows.Rc3TileIdentity(s.Drive.Area,x,y,out var tile))
        {Rc3Count(Rc3Metric.TileMiss);return false;}
        var area=s.Drive.Area;
        var witness=new Rc3LiveTileProof(x,y,tile,candidate);
        bool Live()=>Rc3TileProofCurrent(s,facing,witness);
        int Probe(Vector3 end)=>EmbeddedDriveWindows.Rc3TileLine(area,s.Root.X,s.Root.Y,end.X,end.Y);
        if(!Live())return false;
        Vector3 nearPoint=candidate.Bracket.Near;
        float nearZ=EmbeddedDriveWindows.Rc3FloorHeight(area,&nearPoint);
        if(nearZ!=s.Root.Z||!Live())return false;
        int near=Probe(candidate.Bracket.Near);
        if(near!=1||!Live())return false;
        int beyond=Probe(candidate.Bracket.Beyond);
        if(beyond!=0||!Live())return false;
        int repeat=Probe(candidate.Bracket.Near);
        if(candidate.Bracket.ReliefWitness is Vector3 relief)
        {
            // Native root clearance for the hypothetical full outward
            // placement. Never execute the move or override native refusal.
            if(!Live())return false;
            Vector3 point=relief;
            if(EmbeddedDriveWindows.Rc3FloorHeight(area,&point)!=s.Root.Z||!Live()||
                Probe(relief)!=1||!Live())return false;
            Rc3Count(Rc3Metric.OverlapWitness);
        }
        if(!Rc3HostStepPolicy.TileCorroborated(near,beyond,repeat,Live(),s.Root.Z,nearZ)||
            !ReleaseWallGuard.PublishRc3LiveCandidate(candidate,l.ControllerEpoch,l.Schedule,l.Input.Serial,out contact)||!Live())return false;
        proof=witness;Rc3Count(Rc3Metric.TileCorroborated);return true;
    }

    [UnmanagedCallersOnly]
    private static int OnRc3HostStepLine(nint area,float x,float y,float endX,float endY,
        nint path,int a,int b,uint* blocker,int c)
    {
        var s=_rc3Step;
        // Verified ordinary DriveUpdateLocation call shape: flags 1,0,null,0.
        // Consume the first eligible call; recursive native work sees no scope.
        bool candidate=s!=null&&!s.Seen&&s.Drive.Area==area&&s.Path==path&&a==1&&b==0&&blocker==null&&c==0;
        if(s!=null&&!s.Seen)
        {
            s.Seen=true;
            if(!candidate)Rc3Count(Rc3Metric.LineShapeMiss);
        }
        _rc3Step=null;
        int native;
        try{native=_rc3Line(area,x,y,endX,endY,path,a,b,blocker,c);}
        finally{_rc3Step=s;}
        if(!candidate||s==null)return native;
        Rc3Count(Rc3Metric.MatchedLine);
        if(native!=1){Rc3Count(Rc3Metric.NativeNotClear);return native;}
        Rc3Count(Rc3Metric.NativeClear);
        try
        {
            if(!Rc3Current(s)||!Rc3HostStepPolicy.Chord(s.Root,x,y,endX,endY,out var delta))
            {Rc3Count(Rc3Metric.ChordOrOwnerMiss);return native;}
            var local=s.Drive.Local;
            var facing=EmbeddedDriveWindows.Rc3HostFacing(s.Drive.Actor);
            var state=ReleaseWallGuard.Rc3Read();var window=state.Window;
            bool copied=window!=null&&window.Matches(local.ActorId,local.Id,local.ControllerEpoch,
                local.Input.Serial,Environment.TickCount64,s.Root,facing)&&window.Impact(delta,true)&&
                ReleaseWallGuard.Rc3Current(state)&&Rc3Current(s);
            if(local.Thread!=Environment.CurrentManagedThreadId)
            {
                Rc3Count(Rc3Metric.ForeignThread);
                // Real host chord evaluated against an immutable source copy.
                // Writer coverage is not yet complete; never veto on this alone.
                if(copied&&Interlocked.Increment(ref _rc3CrossThreadCandidates)<=16)
                    try{_log?.Info($"[efp-rc3] cross_thread_contact_candidate host={s.Drive.Sequence} input={local.Input.Serial} authority=false");}catch(Exception){}
                return native;
            }
            // Equal thread IDs alone do not attest a live client/server interval.
            if(!Rc3HostSchedule(local.Schedule)){Rc3Count(Rc3Metric.ScheduleMiss);return native;}
            Rc3Count(Rc3Metric.ScheduledLine);
            if(!Rc3EnforcementQualified)
            {
                Rc3Count(Rc3Metric.ShadowLine);
                ReviewInventory(local.Inventory,s.Root,facing,delta);
                if(window==null)Rc3Count(Rc3Metric.ShadowNoWindow);
                else if(window.Receipt.Root!=s.Root)Rc3Count(Rc3Metric.ShadowRootMismatch);
                else if(window.Receipt.Facing!=facing)Rc3Count(Rc3Metric.ShadowFacingMismatch);
                else if(copied)Rc3Count(Rc3Metric.ShadowContact);
                else Rc3Count(Rc3Metric.ShadowUnmatched);
                return native;
            }
            bool liveHost=false;
            Rc3LiveTileProof proof=default;
            if(!ReleaseWallGuard.TryRc3Contact(local.ActorId,local.Id,local.ControllerEpoch,local.Schedule,s.Root,facing,delta,
                out var contact))
            {
                if(!TryRc3LiveHostContact(s,facing,delta,out contact,out proof))return native;
                liveHost=true;state=ReleaseWallGuard.Rc3Read();window=state.Window;
                copied=window!=null&&ReferenceEquals(window.Receipt,contact)&&window.Impact(delta,true)&&
                    ReleaseWallGuard.Rc3Current(state);
                // Overlap proof is full live inventory, not the one-face
                // copy. It may veto but must not authorize prediction edits.
                if(!copied&&!(contact?.Bracket.ReliefWitness.HasValue==true&&Rc3TileProofCurrent(s,facing,proof)))return native;
            }
            else Rc3Count(Rc3Metric.ClientBracket);
            if(contact==null||!Rc3Current(s))return native;
            // The native line is XY-only. Query the same host height routine
            // used before SetPosition, only for an otherwise matched witness.
            // It may initialize a native tile cache; no movement is trialled.
            Vector3 start=s.Root,end=new(endX,endY,s.Root.Z);
            float z0=EmbeddedDriveWindows.Rc3FloorHeight(area,&start);
            float z1=EmbeddedDriveWindows.Rc3FloorHeight(area,&end);
            if(!Rc3HostStepPolicy.Refuse(native,s.Root,z0,z1,Rc3Current(s)&&
                EmbeddedDriveWindows.Rc3HostFacing(s.Drive.Actor)==facing,
                ReleaseWallGuard.CurrentRc3Contact(contact)&&Rc3HostSchedule(local.Schedule)))
            {Rc3Count(Rc3Metric.FloorOrCurrentMiss);return native;}
            // The caller's verified zero branch returns native DriveRefused.
            // Count only at the final return, not before final revalidation.
            // Preserve an overlap receipt for native outcome confirmation only.
            // Rc3ContactWindow.Impact rejects it for prediction reconciliation.
            if((copied||contact.Bracket.ReliefWitness.HasValue)&&window!=null&&
                ReferenceEquals(window.Receipt,contact)&&ReleaseWallGuard.Rc3Current(state))
                _rc3Veto=new(local.Input.Serial,local.ControllerEpoch,s.Mutation,s.Drive.Sequence,Environment.TickCount64,
                    local.ActorId,local.Id,s.Root,delta,window);
            if(!Rc3Current(s)||!Rc3HostSchedule(local.Schedule)||!ReleaseWallGuard.CurrentRc3Contact(contact)||
                EmbeddedDriveWindows.Rc3HostFacing(s.Drive.Actor)!=facing||
                (liveHost&&(!ReleaseWallGuard.Rc3Current(state)||!Rc3TileProofCurrent(s,facing,proof)))||
                (contact.Bracket.ReliefWitness.HasValue&&(_rc3Veto==null||
                    !ReleaseWallGuard.CurrentRc3OverlapInventory(proof.Candidate,local.ControllerEpoch,local.Schedule)||
                    !Rc3TileProofCurrent(s,facing,proof)||!ReleaseWallGuard.Rc3Current(state))))
            {_rc3Veto=null;Rc3Count(Rc3Metric.FinalFenceMiss);return native;}
            Rc3Count(liveHost?Rc3Metric.LiveVetoReturned:Rc3Metric.ClientVetoReturned);
            if(contact.Bracket.ReliefWitness.HasValue)Rc3Count(Rc3Metric.OverlapVetoReturned);
            if(_rc3Veto!=null)Rc3Count(Rc3Metric.VetoReceipt);
            return 0;
        }
        catch(Exception){_rc3Veto=null;Rc3Count(Rc3Metric.Fault);return native;}
    }

    private static void CompleteRc3Refusal(HostDrive d,uint result,Vector3 root)
    {
        var v=_rc3Veto;
        if(v==null||!v.UpdateConfirmed||v.HostCall!=d.Sequence||result!=EmbeddedDriveWindows.DriveRefused||v.Root!=root)return;
        try
        {
            if(v.Mutation==Interlocked.Read(ref _releaseHostMutation)&&Rc3HostSchedule(d.Local.Schedule)&&Rc3Owner(d,root)&&
                v.Contact.Matches(d.Local.ActorId,d.Local.Id,d.Local.ControllerEpoch,d.Input.Serial,
                    Environment.TickCount64,root,EmbeddedDriveWindows.Rc3HostFacing(d.Actor)))
            {
                Volatile.Write(ref _rc3Completion,v);
                Rc3Count(Rc3Metric.AiConfirmed);
                if(v.Contact.Receipt.Bracket.ReliefWitness.HasValue)Rc3Count(Rc3Metric.OverlapAiConfirmed);
                Rc3ConfirmedDetail(v);
            }
        }
        catch(Exception){/* No completion without native readback. */}
    }

    private static Rc3PredictionStamp Rc3Stamp(ClientArea l,ReleaseLocalPrediction p,Vector3 root)
        =>new(l.Input.Serial,l.ControllerEpoch,p.Watch,p.Generation,l.ActorId,l.Id,root,p.First,p.Second,p.Count);

    // Called only on the local walk owner before the native walk. No
    // cross-thread DB access, trial movement, path-count change or rewind.
    internal static bool TryReconcileRc3Prediction(nint actor,nint area,Vector3 desired)
    {
        if(!Rc3EnforcementQualified||!_rc3Ready||Rc3ClientSchedule<=0||!_rc3Prediction.Valid||!_releasePrediction.Valid)return false;
        var l=Volatile.Read(ref _area);var v=Volatile.Read(ref _rc3Completion);
        var state=ReleaseWallGuard.Rc3Read();
        bool invoked=false;
        try
        {
            if(l==null||v==null||!l.Input.Active||l.Thread!=Environment.CurrentManagedThreadId||
                l.ControllerEpoch!=StableControllerEpoch()||actor==0||area==0||!SinglePlayer()||
                new CNWCObject(actor).Id!=l.ActorId||new CNWCArea(area).Id!=l.Id||
                !CameraDriveService.M11KeyboardPath(actor,area,out bool stopped)||stopped)return false;
            var obj=new CNWCObject(actor);var c=new CNWCCreature(actor);
            Vector3 root=obj.Position;
            var fence=CapturePathFence(actor,area);
            if(fence.Mutation!=_rc3Prediction.Generation||fence.Busy||
                !ReadLocalPrediction(actor,area,fence,out var live)||_releasePrediction!=live||
                c.WaypointCursor!=live.Buffer||root!=desired||c.DesiredPos!=root||
                !v.Matches(_rc3Prediction,Rc3Stamp(l,live,root),
                    Interlocked.Read(ref _releaseHostMutation),Environment.TickCount64)||
                !v.PredictionConflicts(_rc3Prediction))return false;
            Rc3Count(Rc3Metric.PredictionConflict);
            if(Interlocked.Increment(ref _rc3PredictionConflicts)<=16)
                try{_log?.Info($"[efp-rc3] confirmed_host_prediction_conflict host={v.HostCall} input={v.Input} generation={live.Generation}");}catch(Exception){}
            if(!Rc3Reconcile.Boot||!v.CanReconcile(_rc3Prediction)||
                !ReferenceEquals(state.Window,v.Contact))return false;

            // Historical host receipt is insufficient by itself. The source
            // owner must independently revalidate the exact pose and face now.
            bool Current(bool consumed=false)=>Rc3ClientSchedule>0&&ReferenceEquals(Volatile.Read(ref _area),l)&&
                (consumed?Volatile.Read(ref _rc3Completion)==null:ReferenceEquals(Volatile.Read(ref _rc3Completion),v))&&
                ReleaseWallGuard.Rc3Current(state)&&
                l.ControllerEpoch==StableControllerEpoch()&&
                v.Mutation==Interlocked.Read(ref _releaseHostMutation)&&
                CameraService.PlayerCreature()==actor&&obj.Id==l.ActorId&&obj.AreaPtr==area&&
                new CNWCArea(area).Id==l.Id&&obj.Position==root&&c.DesiredPos==root&&
                obj.Orientation==v.Contact.Receipt.Facing&&
                CameraDriveService.M11KeyboardPath(actor,area,out bool stop)&&!stop&&
                !JumpPositionService.AirborneFor(actor)&&c.PathFromServer==0&&c.CorrectionMs==0&&
                c.WaypointCursor==live.Buffer&&CapturePathFence(actor,area)==fence&&
                ReleaseWallGuard.CurrentRc3Contact(v.Contact.Receipt)&&
                v.Matches(_rc3Prediction,Rc3Stamp(l,live,root),v.Mutation,Environment.TickCount64);
            if(!Current()||!ReadLocalPrediction(actor,area,fence,out var readback)||readback!=live||!Current())return false;
            Span<Vector3> points=stackalloc Vector3[2];points.Fill(root);
            // CAS consumes the confirmed host receipt once. No raw waypoint,
            // position, cursor, correction, animation or action writes.
            if(!ReferenceEquals(Interlocked.CompareExchange(ref _rc3Completion,null,v),v))return false;
            // The host mutation stamp can change just before the receipt CAS.
            // Reject even a successfully consumed receipt if the fence moved.
            if(!Current(consumed:true)||!ReadLocalPrediction(actor,area,fence,out var final)||final!=live||
                !Current(consumed:true))return false;
            _rc3Prediction=default;_releasePrediction=default;
            invoked=true;
            Rc3Count(Rc3Metric.PredictionInstallInvoked);
            fixed(Vector3* data=points)InstallObservedPath(actor,(ushort)live.Count,data);
            // This is a native install readback, NOT proof of arrival or
            // retirement of every movement effect. Never retry on failure.
            var afterFence=CapturePathFence(actor,area);
            if(CameraService.PlayerCreature()==actor&&new CNWCObject(actor).AreaPtr==area&&
                afterFence.Watch==fence.Watch&&afterFence.Epoch==fence.Epoch&&
                afterFence.Mutation>fence.Mutation&&afterFence.Mutation==_pathLifetime.Generation&&
                ReadLocalPrediction(actor,area,afterFence,out var after)&&after.Buffer==live.Buffer&&
                after.Count==live.Count&&after.First==root&&(after.Count==1||after.Second==root)&&
                new CNWCCreature(actor).WaypointCursor==after.Buffer&&new CNWCObject(actor).Position==root&&
                new CNWCCreature(actor).DesiredPos==root)Rc3Count(Rc3Metric.PredictionInstallReadback);
            return true;
        }
        catch(Exception){return invoked;} // never fall back to a second edit after invoking the installer
    }
}
#endif
