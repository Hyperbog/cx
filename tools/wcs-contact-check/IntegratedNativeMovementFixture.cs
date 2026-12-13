using System;
using System.Numerics;
using CX.Services.Camera;
using CX.Services.WorldCollision;

// One deterministic scenario using the actual reference kernels and state
// owners. Synthetic poses, native returns and keys are not engine receipts.
internal static class IntegratedNativeMovementFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Integrated native movement: "+why);}
        var key=new CoordinatedKey(1,2,3,4,5);
        var rev=new GeometryRevision(5,2,1);
        var store=new CameraSpatialStore(5,2,new(-6,-6,-2),new(6,6,6));
        SpatialTriangle wall=new(9,90,0,new(new(-5,0,-1),new(5,0,-1),new(0,0,5)),0);
        Expect(store.Reset(rev,new[]{wall},GeometryGap.Material),"wall revision");
        var scratch=new SpatialTriangle[64];
        Vector3 clear=new(0,.5f,1),overlap=new(0,.125f,1);
        (ActorCompoundSample Sample,CameraEnvelope Camera) Pose(Vector3 root)
        {
            ActorPartEnvelope[] expected=[new(1,10,ActorPartRole.Body,root,1)];
            ActorCompoundPart row=new(1,10,ActorAttachmentKind.DirectBody,0,0,"probe","body",null,false,
                Matrix4x4.Identity,1,1,0,0,new(root-new Vector3(.25f),root+new Vector3(.25f),true),0);
            Vector3[] near=[root+new Vector3(-.125f,-.25f,-.125f),root+new Vector3(.125f,-.25f,-.125f),
                root+new Vector3(.125f,-.25f,.125f),root+new Vector3(-.125f,-.25f,.125f)];
            if(!CameraEnvelope.TryCreate(root,near,out var camera))throw new InvalidOperationException("projection");
            return (ActorCompoundSample.Create(1,root,expected,new[]{row},10,0)!,camera);
        }
        var a=Pose(clear);var b=Pose(overlap);
        var wish=clear+new Vector3(2,-1,0);
        var slide=ContactSlideReference.Review(store,rev,1,a.Sample,a.Camera,wish,scratch,65536);
        Expect(slide.Kind==ContactSlideKind.Tangent&&slide.End==clear+2*Vector3.UnitX&&
            slide.RequestedContacts!=0&&slide.Blockers==ActorRuntimeEligibility.HardBlockers,"slide candidate only");

        CoordinatedDriveReview state=default;
        NativeCommandBoundary command=default;
        NativeDrainWindow drain=default;
        NativePathLifetime lifetime=default;
        NativePathFence fence=new(8,5,0,false);
        bool Retained()=>state.State.Legacy==LegacyCorrectionGroup.All&&
            !state.State.Handoff.ReplacementEnabled&&state.State.Blockers==ActorRuntimeEligibility.HardBlockers;
        bool Gap(MovementHandoffGap g)=>(state.State.Handoff.Gaps&g)==g;
        WalkBoundary start=new(clear,clear,0,0,0,0,0,0);
        Expect(state.Input(key,1,CoordinatedIntent.Active)&&Retained(),"active");
        Expect(state.RecordInputFilter(key,1,new(0,1,GroundInputKind.Axis)),"legacy input choice");
        drain.Observe(key,1,CoordinatedIntent.Active,fence,false,100);
        var stamp=new NativeCommandStamp(key,1,6,7,CoordinatedIntent.Active,32,fence,start);
        Expect(command.Begin(stamp,100)==1&&command.Attempt(stamp)==NativeCommandAttemptKind.MatchedActive,"command");
        lifetime.Begin(9);
        Expect(lifetime.Complete(9,true),"observed install");
        var installed=fence with { Mutation=lifetime.Mutation };
        var pending=start with { Count=1,Path=12,Cursor=12,Driving=1,Desired=overlap };
        Expect(state.RecordCommand(key,1,command.Finish(1,stamp with { Fence=installed,Walk=pending },101))&&
            state.State.Command is { Kind:NativeCommandEndKind.SingleMatchedAttempt,PathChanged:true }&&Retained(),"attempt not route");
        Expect(!NativePathFence.AllowsLegacyWrite(fence,installed),"old path edit veto");
        var native=pending with { Actual=overlap };
        var rewound=native with { Actual=clear };
        var evidence=NativeWalkBoundary.Compare(pending,pending,native,rewound);
        Expect((evidence&(WalkBoundaryEvidence.NativeProgress|WalkBoundaryEvidence.LegacyRewind))==
            (WalkBoundaryEvidence.NativeProgress|WalkBoundaryEvidence.LegacyRewind),"native and final differ");
        Expect(state.RecordWalkEffects(key,1,LegacyCorrectionGroup.Rewind)&&state.Sample(key,rewound,4,evidence)&&
            Gap(MovementHandoffGap.LegacyEdits)&&Retained(),"legacy evidence");
        var point=CompoundSweepReference.Review(store,rev,1,a.Sample,a.Camera,new(clear,clear),scratch,65536);
        var geo=new CoordinatedGeometrySample(new(1,7,2,1),10,rev,1,
            new(ActorContact.None,a.Sample.Gaps,point.Work),
            new(ActorMotionContact.Unknown,GeometryGap.Dynamic,0),.1,1024)
            { Compound=a.Sample,CompoundPoint=point };
        Expect(point.Kind==CompoundReviewKind.NoCandidateContact&&state.AttachGeometry(key,1,geo)&&
            Gap(MovementHandoffGap.GeometryIncomplete|MovementHandoffGap.IntervalUnattested|
                MovementHandoffGap.ResidualUnattested|MovementHandoffGap.RouteUnattested)&&Retained(),"sample not authority");

        Expect(state.Input(key,2,CoordinatedIntent.FilteredStop)&&state.State.Geometry==null&&
            state.State.Command==null&&state.State.ObservedEdits==0,"stop resets evidence");
        var ticket=drain.Observe(key,2,CoordinatedIntent.FilteredStop,installed,true,110);
        Expect(ticket.Valid&&ticket.ActiveInput==1&&ticket.StopInput==2,"stop window");
        var stopped=stamp with { Input=2,Intent=CoordinatedIntent.FilteredStop,Mask=0,Fence=installed,Walk=pending };
        Expect(command.Begin(stopped,101)==2&&command.Attempt(stopped)==NativeCommandAttemptKind.UnexpectedWhileStopped&&
            state.RecordCommand(key,2,command.Finish(2,stopped,101))&&Gap(MovementHandoffGap.CommandUnresolved),"stop attempt");
        var host=NativeDrainReference.Host(3,clear,overlap,true);
        Expect(ticket.Current(key,8,2,120)&&host.Kind==DrainHostKind.NoncontinuingReturn&&host.RootChanged,"residual host movement");
        Expect(NativeDrainReference.Client(native,4,installed,0)==DrainClientKind.Pending&&
            state.Sample(key,native,4)&&state.State.Phase==CoordinatedPhase.Draining,"residual client");
        var relief=ContactReliefReference.Review(store,rev,1,b.Sample,b.Camera,clear,clear,scratch,65536);
        Expect(relief.Kind==ContactReliefKind.Improving&&relief.End==clear&&relief.NewContacts==0&&
            relief.Blockers==ActorRuntimeEligibility.HardBlockers,"declared retreat only");
        Expect(ContactReliefReference.Review(store,rev,1,b.Sample,b.Camera,null,clear,scratch,65536).Kind==
            ContactReliefKind.Unknown,"no historical witness");
        var quiet=new WalkBoundary(overlap,overlap,0,0,0,0,0,0);
        Expect(state.Sample(key,quiet with { Correction=512 },0)&&Gap(MovementHandoffGap.Takeover),"reconciliation");
        Expect(state.Sample(key,quiet,0)&&state.State.Phase==CoordinatedPhase.QuietClientSample&&
            Gap(MovementHandoffGap.Takeover|MovementHandoffGap.ResidualUnattested)&&Retained(),"quiet cannot erase hazard");
        Expect(state.Sample(key,quiet,0,WalkBoundaryEvidence.LegacyRewind,true)&&state.Sample(key,quiet,0)&&
            Gap(MovementHandoffGap.LegacyEdits),"legacy hazard retained");
        Expect(state.Sample(key,quiet,-1)&&state.Sample(key,quiet,0)&&Gap(MovementHandoffGap.Scope),"invalid hazard retained");
        Expect(!ticket.Current(key,8,2,1611),"expired not retired");
        Expect(state.Input(key,3,CoordinatedIntent.Active)&&state.State.ObservedHazards==0&&
            !state.AttachGeometry(key,1,geo)&&Retained(),"resume cannot reuse evidence");
        Expect(!drain.Observe(key,3,CoordinatedIntent.Active,installed,false,1620).Valid,"resume closes window");
        Expect(!state.Sample(key with { ControllerEpoch=6 },quiet,0)&&Retained(),"controller revocation");
        store.Invalidate();
        Expect(ContactSlideReference.Review(store,rev,1,a.Sample,a.Camera,wish,scratch,65536).Kind==
            ContactSlideKind.Unknown,"stale world");
        Console.WriteLine($"EFP_INTEGRATED_NATIVE_MOVEMENT_PASS ({n} assertions, synthetic sequence, no movement authorization)");
    }
}
