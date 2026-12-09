using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class CoordinatedDriveFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Coordinated drive: "+why);}
        CoordinatedDriveReview r=default;
        var k=new CoordinatedKey(1,2,3,4,5);
        WalkBoundary quiet=new(Vector3.Zero,Vector3.Zero,0,0,0,0,0,0);
        Expect(r.State.Legacy==LegacyCorrectionGroup.All&&r.State.Blockers==ActorRuntimeEligibility.HardBlockers,"default retains guards");
        Expect(!r.Input(default,1,CoordinatedIntent.Active),"invalid identity");
        Expect(r.Input(k,1,CoordinatedIntent.Active)&&r.State.Phase==CoordinatedPhase.ActiveInput,"fresh intent");
        Expect(r.Input(k,2,CoordinatedIntent.FilteredStop)&&r.State.Phase==CoordinatedPhase.Draining,"blocked before send");
        Expect(r.Sample(k,quiet with { Count=2,Driving=1 },4)&&r.State.Phase==CoordinatedPhase.Draining,"residual path");
        Expect(r.Sample(k,quiet,4)&&r.State.Phase==CoordinatedPhase.Draining,"animation not retired");
        Expect(r.Sample(k,quiet with { Desired=Vector3.One },0)&&r.State.Phase==CoordinatedPhase.Draining,"desired mismatch");
        Expect(r.Sample(k,quiet with { Correction=512 },0)&&r.State.Phase==CoordinatedPhase.NativeTakeover,"correction");
        Expect(r.Sample(k,quiet with { Server=1 },0)&&r.State.Phase==CoordinatedPhase.NativeTakeover,"server path");
        Expect(r.Sample(k,quiet,0)&&r.State.Phase==CoordinatedPhase.QuietClientSample,"quiet only");
        Expect(r.State.Legacy==LegacyCorrectionGroup.All&&r.State.Blockers!=0,"quiet not authority");
        Expect(r.Input(k,3,CoordinatedIntent.Active),"fresh resume");
        Expect(r.Sample(k,quiet,0,WalkBoundaryEvidence.LegacyRewind,true)&&r.State.DesiredEdited&&
            (r.State.Evidence&WalkBoundaryEvidence.LegacyRewind)!=0,"legacy effects retained");
        Expect(r.Input(k,4,CoordinatedIntent.Released),"release");
        Expect(r.Sample(k,quiet with { Driving=1 },0)&&r.State.Phase==CoordinatedPhase.Draining,"drive flag retained");
        Expect(r.Sample(k,quiet with { Actual=new Vector3(float.NaN,0,0) },0)&&r.State.Phase==CoordinatedPhase.Invalid,"invalid readback");
        Expect(!r.Sample(k with { ControllerEpoch=6 },quiet,0)&&r.State.Phase==CoordinatedPhase.Unobserved,"epoch change");
        Expect(r.Input(k,5,CoordinatedIntent.Active)&&!r.Input(k,5,CoordinatedIntent.Active),"duplicate input");
        Expect(r.Input(k,6,CoordinatedIntent.Released),"new input after revocation");
        r.Revoke();Expect(!r.Sample(k,quiet,0),"scope lost");
        foreach(CoordinatedIntent intent in Enum.GetValues<CoordinatedIntent>())
        {
            Expect(r.Input(k,7,intent),"all intents");
            Expect(r.Sample(k,quiet,0)&&r.State.Legacy==LegacyCorrectionGroup.All&&r.State.Blockers!=0,"no independent bypass");
            r.Revoke();
        }
        Console.WriteLine($"EFP_COORDINATED_DRIVE_SELFCHECK_PASS ({n} assertions, observational handoff only)");
    }
}
