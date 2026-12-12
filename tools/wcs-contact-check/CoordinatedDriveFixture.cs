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
        var world=new GeometryRevision((ulong)k.ControllerEpoch,2,1);
        var identity=new CoordinatedGeometryIdentity(1,1,world.Scene,3);
        var geometry=new CoordinatedGeometrySample(identity,10,world,2,
            new(ActorContact.AttachmentInitial,GeometryGap.SceneInventory,10),
            new(ActorMotionContact.Unknown,GeometryGap.Dynamic,0),2,1024);
        Expect(!r.AttachGeometry(k,5,geometry),"old input");
        Expect(!r.AttachGeometry(k,6,geometry with { World=world with { Session=9 } }),"old controller");
        Expect(!r.AttachGeometry(k,6,geometry with { Interval=new(ActorMotionContact.None,GeometryGap.None,0) }),"no invented interval");
        Expect(!r.AttachGeometry(k,6,geometry with { Identity=default }),"missing capture identity");
        Expect(!r.AttachGeometry(k,6,geometry with { Identity=identity with { Scene=9 } }),"wrong scene");
        Expect(!r.AttachGeometry(k,6,geometry with { Identity=identity with { Body=0 } }),"missing body");
        Expect(!r.AttachGeometry(k,6,geometry with { Identity=identity with { Thread=0 } }),"missing thread");
        Expect(!r.AttachGeometry(k,6,geometry with { World=world with { Revision=0 } }),"missing revision");
        Expect(r.AttachGeometry(k,6,geometry)&&r.State.Geometry==geometry,"associated sample");
        var newer=geometry with { Frame=11,Identity=identity with { Capture=2 } };
        Expect(!r.AttachGeometry(k,6,newer with { Identity=identity }),"capture replay");
        Expect(!r.AttachGeometry(k,6,newer with { Identity=newer.Identity with { Body=4 } }),"changed body");
        Expect(!r.AttachGeometry(k,6,newer with { Identity=newer.Identity with { Thread=2 } }),"changed thread");
        Expect(r.AttachGeometry(k,6,newer),"new observation");
        Expect(!r.AttachGeometry(k,6,geometry),"duplicate frame");
        Expect(r.State.Legacy==LegacyCorrectionGroup.All&&r.State.Blockers!=0,"geometry not authority");
        Expect(r.Input(k,7,CoordinatedIntent.Active)&&r.State.Geometry==null,"fresh input retires sample");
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
