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
        // The same finite wall with a verified historical clear pose.
        // No current-eye or root-based guess about the safe side.
        t[0] = new(new(-2,0,-1),new(2,0,-1),new(0,0,4));
        var escape = CameraMotionWindow.Create(owner,100,e,root,lo,hi,t,true,e)
            ?? throw new InvalidOperationException("escape window");
        var back = escape.Evaluate(owner,101,overlap,overlap,root);
        Expect(back.Decision==MotionDecision.ContactEscape && back.Endpoint==root &&
            back.Reason=="retreat","retreat from known side");
        Vector3 partial = overlap+new Vector3(0,.01f,0);
        Expect(escape.Evaluate(owner,101,overlap,overlap,partial).Decision==MotionDecision.ContactEscape,
            "incremental retreat before complete separation");
        var tangent = escape.Evaluate(owner,101,overlap,overlap,overlap+new Vector3(.1f,0,0));
        Expect(tangent.Decision==MotionDecision.ContactEscape && tangent.Reason=="tangent","non-worsening tangent");
        var inward = escape.Evaluate(owner,101,overlap,overlap,new(0,-1,0));
        Expect(inward.Decision==MotionDecision.InitialContact && inward.Endpoint==overlap &&
            inward.Reason=="inward_contact","deeper penetration rejected");
        Expect(escape.Evaluate(owner,101,overlap,root,root).Decision==MotionDecision.ContactEscape,
            "dual origin retains escape classification");
        // Reference inside the wall is rejected, even if caller labels it clear.
        Expect(e.TryTranslate(overlap-root,out var intersecting),"reference translate");
        var unverified = CameraMotionWindow.Create(owner,100,e,root,lo,hi,t,true,intersecting)!;
        Expect(unverified.Evaluate(owner,101,overlap,overlap,root).Reason=="unknown_clear_side",
            "intersecting reference cannot authorize escape");
        // Reverse triangle winding must not reverse the retreat direction.
        t[0]=new(t[0].C,t[0].B,t[0].A);
        var reversed = CameraMotionWindow.Create(owner,100,e,root,lo,hi,t,true,e)!;
        Expect(reversed.Evaluate(owner,101,overlap,overlap,root).Decision==MotionDecision.ContactEscape,
            "escape winding parity");
        // Reference clears both surfaces. Retreat from y=0 but moving into
        // a second wall at y=.5 must still be limited by the new impact.
        MotionTriangle[] corner = [t[0],new(new(-2,.5f,-1),new(2,.5f,-1),new(0,.5f,4))];
        var blocked = CameraMotionWindow.Create(owner,100,e,root,lo,hi,corner,true,e)!;
        var stop=blocked.Evaluate(owner,101,overlap,overlap,root);
        Expect(stop.Decision==MotionDecision.Limited && stop.Endpoint.Y<.5f && stop.Endpoint.Y>overlap.Y,
            "retreat cannot cross a second wall");
        // Two simultaneous contacts must agree; escaping one must not
        // drive further into the other.
        MotionTriangle[] two = [t[0],new(new(0,-2,-1),new(0,2,-1),new(0,0,4))];
        Expect(e.TryTranslate(new(.4f,0,0),out var clearCorner),"corner reference");
        var both=CameraMotionWindow.Create(owner,100,e,root,lo,hi,two,true,clearCorner)!;
        var awayBoth=overlap+new Vector3(.3f,.3f,0);
        Expect(both.Evaluate(owner,101,overlap,overlap,awayBoth).Decision==MotionDecision.ContactEscape,
            "retreat from both contacts");
        var intoOther=overlap+new Vector3(-.1f,.3f,0);
        Expect(both.Evaluate(owner,101,overlap,overlap,intoOther).Reason=="inward_contact",
            "retreat from one contact cannot worsen another");
        Expect(e.TryTranslate(new(4,0,0),out var outside),"outside reference");
        var outOfCoverage=CameraMotionWindow.Create(owner,100,e,root,lo,hi,t,true,outside)!;
        Expect(outOfCoverage.Evaluate(owner,101,overlap,overlap,root).Reason=="unknown_clear_side",
            "reference outside current verified geometry cannot authorize escape");
        // A finite triangle can be clear while its plane is not: side unknown.
        Expect(e.DirectionFromClearSide(new(8,.95f,0),new(9,.95f,0),new(8,.95f,1),Vector3.UnitY)
            ==ContactDirection.Unknown,"plane-straddling reference cannot orient contact");
        Console.WriteLine("WCS_CAMERA_MOTION_SELFCHECK_PASS");
    }
    private static void Expect(bool ok,string label)
    {
        if (!ok) throw new InvalidOperationException("Camera motion: "+label);
    }
}
