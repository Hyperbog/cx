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
        Console.WriteLine("WCS_CAMERA_HISTORY_SELFCHECK_PASS");
    }
    private static void Expect(bool pass,string label)
    {
        if (!pass) throw new InvalidOperationException("Camera history: "+label);
    }
}
