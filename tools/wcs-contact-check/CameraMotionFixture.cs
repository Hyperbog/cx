using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class CameraMotionFixture
{
    internal static void Check()
    {
        Vector3 root = new(0,1,0), eye = new(0,1,1);
        Vector3[] q = [new(-.2f,.9f,.9f),new(.2f,.9f,.9f),new(.2f,.9f,1.1f),new(-.2f,.9f,1.1f)];
        Expect(CameraEnvelope.TryCreate(eye,q,out var e),"envelope");
        MotionTriangle[] t = [new(new(-2,0,-1),new(2,0,-1),new(0,0,4))];
        MotionOwner owner = new(10,20,1);
        Vector3 lo = new(-3,-3,-2), hi = new(3,4,5);
        Expect(CameraMotionWindow.Create(owner,100,e,root,lo,hi,t,false)==null,"incomplete capture");
        var window = CameraMotionWindow.Create(owner,100,e,root,lo,hi,t,true) ?? throw new InvalidOperationException("window");
        t[0] = default; // caller's buffer is no longer the published data
        var r = window.Evaluate(owner,100,root,root,new(0,-1,0));
        Expect(r.Decision==MotionDecision.Limited && MathF.Abs(r.Endpoint.Y-.11f)<1e-5f,"nearest limit and safety margin");
        Expect(window.Evaluate(owner,101,root,root,new(0,2,0)).Decision==MotionDecision.Clear,"retreat");
        Expect(window.Evaluate(owner,101,root,root,new(1,1,0)).Decision==MotionDecision.Clear,"tangent");
        Expect(window.Evaluate(owner,101,root,new(0,2,0),new(0,-1,0)).Endpoint==new Vector3(0,2,0),"stale start cannot redirect");
        Expect(window.Evaluate(owner,101,new(0,.2f,0),new(0,1,0),new(0,-1,0)).Endpoint==new Vector3(0,1,0),"distinct origin never redirects");
        Expect(window.Evaluate(owner,200,root,root,new(0,2,0)).Decision==MotionDecision.Pending,"expired");
        Expect(window.Evaluate(owner with { Epoch=2 },101,root,root,root).Decision==MotionDecision.Pending,"invalidated pose");
        Expect(window.Evaluate(owner with { Actor=11 },101,root,root,root).Decision==MotionDecision.Pending,"wrong actor");
        Expect(window.Evaluate(owner,101,root,root,new(0,5,0)).Decision==MotionDecision.Pending,"outside coverage");
        Vector3 overlap = new(0,.05f,0);
        Expect(window.Evaluate(owner,101,overlap,overlap,root).Decision==MotionDecision.InitialContact,"overlap not falsely clear");
        Expect(window.Evaluate(owner,200,root,root,root).Reason=="expired","expiry diagnostic");
        Expect(window.Evaluate(owner,101,root,root,new(0,5,0)).Reason=="outside_coverage","coverage diagnostic");
        Expect(window.Evaluate(owner,101,root,root,new(0,-2,0)).Decision==MotionDecision.Limited,
            "complete crossing from known clear side");
        Console.WriteLine("WCS_CAMERA_MOTION_SELFCHECK_PASS");
    }
    private static void Expect(bool ok,string label)
    {
        if (!ok) throw new InvalidOperationException("Camera motion: "+label);
    }
}
