using System;
using System.Numerics;
using CX.Services.Camera;
using CX.Services.WorldCollision;

internal static class MovementHandoffFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Handoff: "+why);}
        CoordinatedDriveReview r=default;
        var k=new CoordinatedKey(1,2,3,4,5);
        var choice=new GroundInputChoice(1,0,GroundInputKind.Axis);
        var matched=new NativeCommandResult(NativeCommandEndKind.SingleMatchedAttempt,1,1,
            NativeCommandAttemptKind.MatchedActive,true,false);
        bool Retained()=>r.State.Handoff.Legacy==LegacyCorrectionGroup.All&&
            !r.State.Handoff.ReplacementEnabled&&r.State.Handoff.Blockers==ActorRuntimeEligibility.HardBlockers;
        bool Gap(MovementHandoffGap g)=>(r.State.Handoff.Gaps&g)!=0;
        Expect(Retained()&&Gap(MovementHandoffGap.Scope),"default");
        Expect(r.Input(k,1,CoordinatedIntent.Active),"input");
        Expect(!r.RecordInputFilter(k,2,choice)&&Gap(MovementHandoffGap.InputMissing),"wrong input");
        Expect(r.RecordInputFilter(k,1,choice)&&r.State.ObservedEdits==LegacyCorrectionGroup.Input,"actual input edit");
        Expect(!r.RecordInputFilter(k,1,choice),"duplicate filter");
        Expect(!r.RecordWalkEffects(k,1,LegacyCorrectionGroup.Input),"wrong writer");
        Expect(r.RecordWalkEffects(k,1,LegacyCorrectionGroup.Redirect)&&
            r.RecordWalkEffects(k,1,LegacyCorrectionGroup.Restore|LegacyCorrectionGroup.Rewind)&&
            r.State.ObservedEdits==LegacyCorrectionGroup.All,"all actual edits");
        Expect(!r.RecordCommand(k with { ControllerEpoch=6 },1,matched),"wrong controller");
        Expect(r.RecordCommand(k,1,matched)&&!Gap(MovementHandoffGap.CommandMissing)&&
            !Gap(MovementHandoffGap.CommandUnresolved)&&Retained(),"matched attempt still blocked");
        Expect(!r.RecordCommand(k,1,matched)&&Gap(MovementHandoffGap.CommandMissing),"duplicate command retires");
        Expect(r.Input(k,2,CoordinatedIntent.Released)&&r.State.ObservedEdits==0&&
            !r.State.WalkObserved&&r.State.Command==null&&r.State.LegacyInput==null,"new input clears");
        var quiet=new WalkBoundary(Vector3.Zero,Vector3.Zero,0,0,0,0,0,0);
        Expect(r.Sample(k,quiet,0)&&Gap(MovementHandoffGap.ResidualUnattested)&&Retained(),"quiet not retirement");
        Expect(r.Sample(k,quiet with { Server=1 },0)&&Gap(MovementHandoffGap.Takeover),"native takeover");
        var rev=new GeometryRevision(5,2,1);
        var geo=new CoordinatedGeometrySample(new(1,1,2,3),10,rev,1,
            new(ActorContact.None,GeometryGap.None,1),new(ActorMotionContact.Unknown,GeometryGap.Dynamic,0),2,70000);
        Expect(r.AttachGeometry(k,2,geo)&&Gap(MovementHandoffGap.GeometryIncomplete)&&
            Gap(MovementHandoffGap.IntervalUnattested)&&Gap(MovementHandoffGap.PhysicalUnattested)&&
            Gap(MovementHandoffGap.Cost)&&Retained(),"geometry not authority");
        r.Revoke();
        Expect(!r.RecordWalkEffects(k,2,LegacyCorrectionGroup.Rewind)&&Retained(),"revoked");
        Console.WriteLine($"EFP_MOVEMENT_HANDOFF_REFERENCE_PASS ({n} assertions, legacy retained atomically)");
    }
}
