using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class CameraEnvelopeFixture
{
    internal static void Check()
    {
        var eye = new Vector3(0, 1, 1);
        Vector3[] q = [new(-.2f,.9f,.9f), new(.2f,.9f,.9f),
                       new(.2f,.9f,1.1f), new(-.2f,.9f,1.1f)];
        Expect(CameraEnvelope.TryCreate(eye, q, out var e), "valid ordered near quad");
        Vector3 a = new(-2,0,-1), b = new(2,0,-1), c = new(0,0,4);
        Vector3 inward = new(0,-2,0);
        MotionTriangle[] facade=[new(a,b,c)];
        var free=e.ConstrainFrom(eye,e,facade,512);
        Expect(free.Kind==EyeConstraint.Desired&&free.Position==eye,"unchanged clear view");
        Expect(e.TryTranslate(inward,out var across),"desired behind thin wall");
        var replay=new CameraEyeReplay();
        var history=new CameraPoseHistory();
        var owner=new EyeReplayOwner(new(1,2,3,4,5),6,7);
        EyeConstraintResult Frame(int frame,CameraEnvelope pose,MotionTriangle[] faces,uint camera=6)
        {
            var window=CameraMotionWindow.Create(new(3,4,(ulong)frame),frame,pose,Vector3.Zero,
                new(-5),new(5),faces,true)!;
            var observation=history.Observe(owner.World,frame,frame,window);
            var result=replay.Observe(owner with {Camera=camera},frame,frame,observation);
            Expect(window.Pose.Equals(pose)&&result.Work<=12288,"isolated bounded simulation");
            return result;
        }
        Expect(Frame(1,e,facade).Kind==EyeConstraint.Unknown,"seed without invented movement");
        var first=Frame(2,across,facade);
        Expect(first.Kind==EyeConstraint.Limited&&first.Position.Y>.1f,"replayed crossing");
        var repeat=Frame(3,across,facade);
        Expect(repeat.Kind==EyeConstraint.Limited&&repeat.Position.Y>.1f,$"persistent wall {repeat}");
        var back=Frame(4,e,facade);
        Expect(back.Kind==EyeConstraint.Desired&&back.Position==eye,$"release on retreat {back}");
        Expect(Frame(6,across,facade).Kind==EyeConstraint.Unknown,"missing frame");
        Frame(7,e,facade);
        Frame(8,e,facade);
        Expect(Frame(9,across,facade,8).Kind==EyeConstraint.Unknown,"changed camera");
        Frame(10,e,facade);
        Frame(11,e,facade);
        var crowded=new MotionTriangle[129];
        Array.Fill(crowded,facade[0]);
        Expect(Frame(12,across,crowded).Kind==EyeConstraint.Unknown,"candidate overflow");
        Expect(Frame(13,across,facade).Kind==EyeConstraint.Unknown,"no reuse after overflow");
        Frame(14,e,facade);
        Frame(15,e,facade);
        Expect(Frame(16,across,[]).Kind==EyeConstraint.Unknown,"missing geometry");
        var limit=across.ConstrainFrom(eye,e,facade,512);
        Expect(limit.Kind==EyeConstraint.Limited&&limit.Position.Y>.1f&&limit.Position.Y<.101f,
            "near plane stops before thin wall even with clear endpoint");
        Expect(e.TryTranslate(new(0,-.95f,0),out var clipped),"clipped near plane");
        Expect(clipped.ConstrainFrom(eye,e,facade,512).Kind==EyeConstraint.Limited,
            "clear eye with near plane through wall");
        Expect(e.ConstrainFrom(eye,across,facade,512).Kind==EyeConstraint.TransitionBlocked,
            "previous view on opposite side");
        Expect(e.ConstrainFrom(new(0,.05f,1),e,facade,512).Kind==EyeConstraint.AnchorContact,
            "invalid anchor cannot seed clearance");
        Expect(across.ConstrainFrom(eye,e,facade,3).Kind==EyeConstraint.Unknown,
            "exhausted budget never clears");
        Expect(e.ConstrainFrom(eye,e,[],512).Kind==EyeConstraint.Unknown,"absent inventory");
        Expect(e.ConstrainFrom(eye,e,[new(a,b,a)],512).Kind==EyeConstraint.Unknown,"invalid surface");
        Expect(e.SweepTriangle(a,b,c,inward,out float t) == EnvelopeContact.Impact &&
            MathF.Abs(t - .45f) < 1e-5f, "continuous frontal impact, no tunnelling");
        Expect(e.SweepTriangle(c,b,a,inward,out float reverse) == EnvelopeContact.Impact &&
            MathF.Abs(reverse - t) < 1e-5f, "two-sided winding parity");
        Expect(e.SweepTriangle(a,b,c,-inward,out _) == EnvelopeContact.Clear, "retreat from clear start");
        Expect(e.SweepTriangle(a,b,c,Vector3.UnitX,out _) == EnvelopeContact.Clear, "parallel motion outside wall");
        Vector3 far = new(8,0,0);
        Expect(e.SweepTriangle(a+far,b+far,c+far,inward,out _) == EnvelopeContact.Clear, "finite wall, no infinite plane");
        // A small triangle hits the near-plane interior, not the corner rays.
        Expect(e.SweepTriangle(new(-.02f,0,.98f),new(.02f,0,.98f),new(0,0,1.02f),
            inward,out t) == EnvelopeContact.Impact && MathF.Abs(t-.45f)<1e-5f, "sub-corner obstacle");
        for(int i=0;i<q.Length;i++) q[i].Y -= .95f;
        Expect(CameraEnvelope.TryCreate(eye+new Vector3(0,-.95f,0),q,out var overlap), "valid overlapping pose");
        Expect(overlap.SweepTriangle(a,b,c,Vector3.Zero,out t) == EnvelopeContact.InitialContact && t == 0f,
            "stationary initial intersection");
        Expect(overlap.SweepTriangle(a,b,c,-inward,out _) == EnvelopeContact.InitialContact,
            "overlap separately classified even on retreat");
        Expect(e.TrySweptBounds(inward,out var lo,out var hi) &&
            MathF.Abs(lo.Y+1.1f)<1e-5f && hi.Y==1f && lo.X==-.2f && hi.X==.2f, "broadphase covers full swept volume");
        Expect(e.SweepTriangle(a,b,a,inward,out _) == EnvelopeContact.Invalid, "degenerate triangle rejected");
        Expect(e.SweepTriangle(a,b,c,new(float.NaN,0,0),out _) == EnvelopeContact.Invalid, "nonfinite motion rejected");
        Expect(!CameraEnvelope.TryCreate(eye,q.AsSpan(0,3),out _), "missing near corner rejected");
        q[2].Y += .1f;
        Expect(!CameraEnvelope.TryCreate(eye,q,out _), "nonplanar quad rejected");
        Expect(default(CameraEnvelope).SweepTriangle(a,b,c,inward,out _) == EnvelopeContact.Invalid, "default rejected");
        // Renderer projection convention: reversed-depth NDC z=1 maps to the
        // actual near quad; the wider horizontal projection changes its reach.
        var vp = new Matrix4x4(.5f,0,0,0, 0,1,0,0, 0,0,0,-1, 0,0,.1f,0);
        Span<Vector3> projected = stackalloc Vector3[4];
        Expect(FiniteWallFace.NearQuad(vp,projected), "renderer-derived near quad");
        Expect(CameraEnvelope.TryCreate(Vector3.Zero,projected,out var wide), "renderer-derived wide envelope");
        Expect(wide.TrySweptBounds(Vector3.Zero,out lo,out hi) &&
            MathF.Abs(hi.X-.2f)<1e-5f && MathF.Abs(lo.Z+.1f)<1e-5f, "projection determines extent");
        // Analytic projection at the Peninsula coordinate scale, and much
        // farther from the origin. Compare translated copies of one shape.
        const float near=.1f, farZ=100f;
        var gl = new Matrix4x4(.5f,0,0,0, 0,1,0,0, 0,0,-(farZ+near)/(farZ-near),-1,
            0,0,-2*farZ*near/(farZ-near),0);
        for(int i=0;i<96;i++)
        {
            var rot=Matrix4x4.CreateFromYawPitchRoll(i*.071f,i*.019f,i*.013f);
            Vector3 origin = i%2==0 ? new(141.84317f,45.110382f,5.9829965f) : new(2048.25f,-1024.5f,64f);
            var view=Matrix4x4.CreateTranslation(-origin)*rot;
            Expect(CameraEnvelope.TryProjected(origin,view,gl,out var world),"camera-relative projection");
            Expect(CameraEnvelope.TryProjected(Vector3.Zero,rot,gl,out var local),"origin projection");
            Expect(world.TrySweptBounds(Vector3.Zero,out var wlo,out var whi) &&
                local.TrySweptBounds(Vector3.Zero,out var llo,out var lhi) &&
                Vector3.Distance(wlo-origin,llo)<.0005f && Vector3.Distance(whi-origin,lhi)<.0005f,
                "translation invariant bounds");
            Expect(world.TryTranslate(new(.013f,-.028f,.007f),out _),"translation preserves validated shape");
        }
        Expect(!CameraEnvelope.TryProjected(new(1,2,3),Matrix4x4.Identity,gl,out _),"eye/view mismatch rejected");
        Console.WriteLine("WCS_CAMERA_ENVELOPE_SELFCHECK_PASS");
    }

    private static void Expect(bool ok,string label)
    {
        if (!ok) throw new InvalidOperationException("Camera envelope: "+label);
    }
}
