using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class CameraHistoryFixture
{
    internal static void Check()
    {
        Vector3 root=new(0,1,0), eye=new(0,1,1);
        Vector3[] q=[new(-.2f,.9f,.9f),new(.2f,.9f,.9f),new(.2f,.9f,1.1f),new(-.2f,.9f,1.1f)];
        Expect(CameraEnvelope.TryCreate(eye,q,out var e),"pose");
        MotionTriangle[] triangles=[new(new(-2,0,-1),new(2,0,-1),new(0,0,4))];
        CameraHistoryOwner identity=new(1,2,10,20,30);
        MotionOwner owner=new(10,20,1);
        Vector3 lo=new(-3,-3,-2),hi=new(3,4,5);
        CameraMotionWindow At(Vector3 offset,long tick)
        {
            Expect(e.TryTranslate(offset,out var pose),"translate");
            return CameraMotionWindow.Create(owner,tick,pose,root+offset,lo,hi,triangles,true)!;
        }
        var h=new CameraPoseHistory();
        Expect(h.Observe(identity,1,100,At(Vector3.Zero,100)).Status=="bootstrap_clear","bootstrap");
        Vector3 approach=new(0,-.5f,0);
        Expect(h.Observe(identity,2,110,At(approach,110)).ReferenceFrame==2,"advance on clear bridge");
        Vector3 overlap=new(0,-.95f,0);
        var contact=h.Observe(identity,3,120,At(overlap,120));
        Expect(contact.Status=="contact_retained" && contact.ReferenceFrame==2,"retain before overlap");
        Expect(contact.Window.Evaluate(owner,120,root+overlap,root+overlap,root+approach).Decision==
            MotionDecision.ContactEscape,"historical side used for retreat");
        Vector3 beyond=new(0,-1.5f,0);
        var crossed=h.Observe(identity,4,130,At(beyond,130));
        Expect(crossed.Status=="bridge_contact" && crossed.ReferenceFrame==2,"full crossing not reanchored");
        Expect(crossed.Window.Evaluate(owner,130,root+beyond,root+beyond,root+beyond).Reason==
            "history_unverified","far side not ordinary clear");
        h.Gap();
        Expect(h.Observe(identity,8,180,At(beyond,180)).ReferenceFrame==2,"gap cannot reseed far side");
        h.Gap();
        Expect(h.Observe(identity,10,200,At(approach,200)).Status=="spatial_reconnected","clear spatial reconnection");
        // Recovery from observed overlap is a spatial reconnection, not
        // uninterrupted history, even when consecutive frames are present.
        h.Observe(identity,11,210,At(overlap,210));
        Expect(h.Observe(identity,12,220,At(approach,220)).Status=="spatial_reconnected","post-contact reconnection");
        // The history cannot authorize a reference missing from the current
        // capture, and must not replace it with an unrelated clear pose.
        Expect(e.TryTranslate(new(0,-2f,0),out var remote),"remote");
        var remoteWindow=CameraMotionWindow.Create(owner,230,remote,root+new Vector3(0,-2,0),
            new(-1,-2,-1),new(1,-.5f,2),ReadOnlySpan<MotionTriangle>.Empty,true)!;
        var lost=h.Observe(identity,13,230,remoteWindow);
        Expect(lost.Status=="reference_unverified" && lost.ReferenceFrame==12,"lost reference coverage");
        var sim=new CameraEyeReplay();
        var key=new EyeReplayOwner(identity,4,5);
        sim.Observe(key,13,230,lost with {Window=At(beyond,230)});
        var saved=h.ReferenceFor(identity)!.Value;
        Expect(!sim.Rejoin(key,13,230,saved,At(beyond,230)),"rejoin cannot cross wall");
        Expect(!sim.Rejoin(key,13,230,saved,remoteWindow),"empty coverage");
        Expect(!sim.Rejoin(key,13,231,saved,At(approach,230)),"stale bridge");
        Expect(!sim.Rejoin(key,13,230,saved,At(approach,230)),"substituted eye rejected");
        sim.Observe(key,14,240,lost with {Window=At(approach,240)});
        Expect(sim.Rejoin(key,14,240,saved,At(approach,240))&&h.ReferenceFor(identity)!.Value.Equals(saved),
            "same side simulation only");
        Expect(h.Observe(identity with { Scene=31 },14,240,At(beyond,240)).Status=="bootstrap_clear","new scene identity");
        var cold=new CameraPoseHistory();
        Expect(cold.Observe(identity,1,100,At(overlap,100)).Status=="no_clear_reference","cold overlap");
        Expect(cold.Observe(identity,2,110,At(beyond,110)).Status=="no_clear_reference","cold overlap cannot seed far side");
        // Changed orientation: conservative bridge must not claim an exact sweep.
        Vector3[] turned=[new(-.2f,1.1f,1.1f),new(.2f,1.1f,1.1f),new(.2f,1.1f,.9f),new(-.2f,1.1f,.9f)];
        Expect(CameraEnvelope.TryCreate(eye,turned,out var rotated),"rotated");
        var turnedWindow=CameraMotionWindow.Create(owner,100,rotated,root,lo,hi,triangles,true)!;
        Expect(turnedWindow.BridgeFailure(e)==null,"rotation bound clear in open space");
        Expect(rotated.TryTranslate(overlap,out var nearTurn),"near rotation");
        var nearWindow=CameraMotionWindow.Create(owner,100,nearTurn,root+overlap,lo,hi,triangles,true)!;
        // This declared arc rotates away while the eye approaches, remaining
        // clear despite the old spherical broadphase overlapping the wall.
        Expect(nearWindow.BridgeFailure(e)==null,"near-wall clear turn and translation");
        LocalRecovery(e,owner,identity);
        Console.WriteLine("WCS_CAMERA_HISTORY_SELFCHECK_PASS");
    }
    private static void LocalRecovery(CameraEnvelope e,MotionOwner owner,CameraHistoryOwner identity)
    {
        // The straight anchor-to-current chord crosses a second finite wall.
        // The actual consecutive path skirts that wall while retreating from
        // the first. Local contact history must recover without the old box.
        MotionTriangle floorWall=new(new(-4,0,-1),new(4,0,-1),new(0,0,4));
        MotionTriangle divider=new(new(.5f,.2f,-1),new(.5f,2,-1),new(.5f,1,4));
        MotionTriangle[] walls=[floorWall,divider];
        var h=new CameraPoseHistory();
        CameraHistoryResult Step(long frame,float x,float y)
        {
            Expect(e.TryTranslate(new(x,y-1,0),out var pose),"local pose");
            // Deliberately shrink capture around each local observation.
            Vector3 lo=new(x-.7f,y-.7f,-2),hi=new(x+.7f,y+.7f,5);
            return h.Observe(identity,frame,frame*10,
                CameraMotionWindow.Create(owner,frame*10,pose,new(x,y,0),lo,hi,walls,true)!);
        }
        Expect(Step(1,0,.4f).Status=="bootstrap_clear","local bootstrap");
        Expect(Step(2,0,.05f).Status=="contact_retained","local contact");
        Step(3,.3f,.05f); Step(4,.6f,.05f); Step(5,.9f,.05f);
        var recover=Step(6,.9f,.4f);
        Expect(recover.Status=="local_reconnected" && recover.ReferenceFrame==6,
            "recover after local retreat beyond anchor coverage");
        Expect(Step(7,1.1f,.4f).Status=="continuous_clear","advance recovered reference");

        // An adjacent coplanar triangle with reversed winding can inherit
        // the known side while the camera already straddles the seam.
        var ledger=new CameraContactEpisode();
        MotionTriangle a=new(new(-1,0,0),new(1,0,0),new(-1,0,2));
        MotionTriangle b=new(new(1,0,0),new(-1,0,2),new(1,0,2));
        Expect(ledger.Record(e,a),"initial ledger side");
        Expect(e.TryTranslate(new(0,-.95f,0),out var intersecting),"seam pose");
        Expect(ledger.Record(intersecting,b) && ledger.Count==2,"coplanar seam side");
        Expect(!ledger.Resolve(intersecting),"overlap cannot discharge");
        Expect(ledger.Resolve(e),"both seam triangles discharged on original side");
        // A shared edge at a crease does not justify guessing a side.
        ledger.Reset();
        MotionTriangle seed=new(new(0,0,0),new(0,0,2),new(1,0,0));
        MotionTriangle crease=new(seed.A,seed.B,new(0,1,0));
        Expect(ledger.Record(e,seed),"crease seed");
        Expect(!ledger.Record(intersecting,crease),"no side inheritance across crease");
        // A complete crossing stays unresolved even after traveling outside
        // the old anchor box; never reset solely for distance or elapsed time.
        h=new CameraPoseHistory();
        Step(1,0,.4f); Step(2,0,.05f); Step(3,0,-.2f);
        var far=Step(4,0,-.5f);
        Expect(far.ReferenceFrame==1 && far.Status!="local_reconnected","opposite side cannot reseed");
        // A missing observation cannot be repaired by an unrelated local pose.
        h=new CameraPoseHistory();
        Step(1,0,.4f); Step(2,0,.05f); h.Gap();
        Step(4,.3f,.05f); Step(5,.6f,.05f); Step(6,.9f,.05f);
        Expect(Step(7,.9f,.4f).ReferenceFrame==1,"gap cannot authorize local recovery");
    }

    private static void Expect(bool pass,string label)
    {
        if (!pass) throw new InvalidOperationException("Camera history: "+label);
    }
}
