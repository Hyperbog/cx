using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class GeometryCaptureFixture
{
    internal static void Check()
    {
        int checks=0;
        void Expect(bool ok,string label)
        {
            checks++;
            if (!ok) throw new InvalidOperationException("Geometry capture: "+label);
        }
        var owner=new GeometryCaptureOwner(7);
        Vector3 lo=new(-10),hi=new(10);
        var empty=Array.Empty<MotionTriangle>();
        CameraGeometrySnapshot? Finish(GeometryRevision r,long until=110,GeometryGap gaps=0)
            => owner.FinishCapture(r,until,lo,hi,empty,gaps);
        GeometrySweep Review(CameraGeometrySnapshot? s,long tick=100)
            => owner.Review(s,tick,tick,Vector3.Zero,Vector3.UnitX,.1);
        var a=owner.BeginCapture(1,100);
        var old=Finish(a);
        var b=owner.BeginCapture(1,100);
        Expect(a.Session==7 && b.Scene==1 && b.Revision==a.Revision+1,"fresh same-tick revision");
        Expect(Finish(a)==null,"obsolete completion");
        var fresh=Finish(b);
        Expect(fresh!=null,"current completion");
        Expect(Finish(b)==null,"duplicate completion");
        Expect(Review(old).Reason==GeometrySweepReason.Stale,"obsolete snapshot");
        Expect(Review(fresh).Reason==GeometrySweepReason.Stale,"refused review retires capture");
        var c=owner.BeginCapture(1,100);
        fresh=Finish(c);
        Expect(Review(fresh).Kind==GeometrySweepKind.Clear,"single attested review");
        Expect(Review(fresh).Reason==GeometrySweepReason.Stale,"one review only");
        fresh=Finish(owner.BeginCapture(1,100));
        owner.Invalidate();
        Expect(Review(fresh).Reason==GeometrySweepReason.Stale,"explicit invalidation");
        a=owner.BeginCapture(1,100);
        Expect(Finish(a,100)==null && Finish(a)==null,"failed completion not reusable");
        fresh=Finish(owner.BeginCapture(1,100));
        Expect(Review(fresh,101).Reason==GeometrySweepReason.Stale,"different observation tick");
        fresh=Finish(owner.BeginCapture(1,100));
        Expect(owner.BeginCapture(1,99)==default,"clock regression");
        Expect(Review(fresh).Reason==GeometrySweepReason.Stale,"bad capture invalidates prior");
        a=owner.BeginCapture(1,100);
        b=owner.BeginCapture(2,100);
        Expect(b.Scene==2 && b.Revision>a.Revision && Finish(a)==null,"scene generation change");
        fresh=Finish(b,gaps:GeometryGap.Dynamic);
        Expect(Review(fresh).Reason==GeometrySweepReason.Incomplete,"motion uncertainty retained");
        Expect(new GeometryCaptureOwner(0).BeginCapture(1,100)==default,"invalid session");
        Expect(owner.BeginCapture(0,100)==default,"invalid scene");
        Expect(owner.BeginCapture(1,long.MaxValue)==default,"no overflowing lifetime");
        Console.WriteLine($"EFP_GEOMETRY_CAPTURE_SELFCHECK_PASS ({checks} assertions)");
    }
}
