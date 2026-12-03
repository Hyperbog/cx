using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class CameraProjectionTransitionFixture
{
    internal static void Check()
    {
        int checks=0;
        void Expect(bool ok,string label)
        {
            checks++;
            if (!ok) throw new InvalidOperationException("Projection transition: "+label);
        }
        Matrix4x4 Lens(float n,float x,float y)
        {
            const float f=100;
            return new(1/x,0,0,0,0,1/y,0,0,0,0,-(f+n)/(f-n),-1,
                0,0,-2*f*n/(f-n),0);
        }
        CameraProjectionSample Sample(Vector3 eye,float n,float x,float y,float yaw=0)
            => new(eye,Matrix4x4.CreateTranslation(-eye)*Matrix4x4.CreateRotationY(yaw),Lens(n,x,y));
        var a=Sample(Vector3.Zero,.1f,4,.5f);
        var b=Sample(Vector3.Zero,.4f,.25f,.5f);
        var obs=new CameraObservation(1,2,3,4,100);
        var request=new CameraReferenceRequest(obs,a,b,0,CameraProjectionPath.LinearNearAndSlopes);
        var owner=new CameraAuthorizationOwner(11);
        var empty=Array.Empty<MotionTriangle>();
        CameraReferenceDecision Run(CameraReferenceRequest r,MotionTriangle[]? tris=null,
            GeometryGap gaps=0,float bounds=10)
        {
            var t=owner.Begin(r);
            Expect(t!=default && owner.Finish(t,101,new(-bounds),new(bounds),tris??empty,gaps),
                "fresh capture");
            return owner.Review(r);
        }
        Expect(CameraProjectionTransition.TryReserve(a,b,0,out double radius),"mixed lens reserve");
        // Independent midpoint and sampled sanity check of the declared path.
        // Float lens reconstruction can differ from nominal test parameters.
        for(int i=0;i<=100;i++)
        {
            double t=i/100d,n=.1+.3*t,x=4-3.75*t,y=.5;
            double reach=n*Math.Sqrt(1+x*x+y*y);
            Expect(radius>=reach,"sample enclosed");
        }
        var wall=new MotionTriangle(new(.5f,-.03f,-.25f),new(.5f,.03f,-.25f),
            new(.5f,0,-.28f));
        var mid=Sample(Vector3.Zero,.25f,2.125f,.5f);
        Expect(CameraEnvelope.TryProjected(a.Eye,a.View,a.Projection,out var ea),"start envelope");
        Expect(CameraEnvelope.TryProjected(b.Eye,b.View,b.Projection,out var eb),"end envelope");
        Expect(ea.TryRotationReserve(0,out double ar) && eb.TryRotationReserve(0,out _),"endpoint reserves");
        eb.TryRotationReserve(0,out double br);
        Expect(CameraSphere.Sweep(a.Eye,a.Eye,ar,wall,out _)==EnvelopeContact.Clear &&
            CameraSphere.Sweep(b.Eye,b.Eye,br,wall,out _)==EnvelopeContact.Clear,"both endpoints clear");
        Expect(CameraEnvelope.TryProjected(mid.Eye,mid.View,mid.Projection,out var em) &&
            em.SweepTriangle(wall.A,wall.B,wall.C,Vector3.Zero,out _)==EnvelopeContact.InitialContact,
            "intermediate actual pyramid intersects");
        Expect(Run(request,new[]{wall}).Kind==CameraReferenceKind.Contact,"intermediate reserve refuses");
        Expect(Run(request).Kind==CameraReferenceKind.ClearReference,"mixed transition clear");
        Expect(Run(request with { Path=CameraProjectionPath.Fixed }).Kind==
            CameraReferenceKind.ProjectionUnresolved,"no implicit interpolation");
        Expect(Run(request with { Path=(CameraProjectionPath)99 }).Kind==
            CameraReferenceKind.ProjectionUnresolved,"unknown path");
        var moving=request with { Finish=Sample(Vector3.UnitX,.3f,1,2,1.1f) };
        Expect(Run(moving).Kind==CameraReferenceKind.ClearReference,"translation rotation lens");
        var rotation=request with { Finish=Sample(Vector3.Zero,.1f,4,.5f,1.4f) };
        Expect(Run(rotation).Kind==CameraReferenceKind.ClearReference,"rotation only");
        Expect(Run(request,gaps:GeometryGap.Dynamic).Kind==CameraReferenceKind.GeometryUnknown,
            "dynamic gap");
        Expect(Run(request,bounds:1).GeometryReason==GeometrySweepReason.OutsideCoverage,
            "whole reserve coverage");
        var scale=b with { View=Matrix4x4.CreateScale(2) };
        Expect(Run(request with { Finish=scale }).Kind==CameraReferenceKind.ProjectionUnresolved,
            "scale not rigid");
        var mirror=b with { View=Matrix4x4.CreateScale(-1,1,1) };
        Expect(!CameraProjectionTransition.TryReserve(a,mirror,0,out _),"reflection not proper");
        var asym=b.Projection; asym.M31=.2f;
        Expect(Run(request with { Finish=b with { Projection=asym } }).Kind==
            CameraReferenceKind.ProjectionUnresolved,"asymmetric lens");
        var malformed=b.Projection; malformed.M33=float.NaN;
        Expect(!CameraProjectionTransition.TryReserve(a,b with { Projection=malformed },0,out _),
            "nonfinite lens");
        Expect(!CameraProjectionTransition.TryReserve(a,b,double.MaxValue,out _),"overflow reserve");
        Expect(CameraProjectionTransition.TryReserve(a,b,.25,out double padded) &&
            padded>=radius+.25-1e-14,"skin included");
        var ticket=owner.Begin(request);
        Expect(owner.Finish(ticket,101,new(-10),new(10),empty,0),"capture for path mismatch");
        Expect(owner.Review(request with { Path=CameraProjectionPath.Fixed }).Kind==
            CameraReferenceKind.Refused,"path identity");
        Expect(owner.Review(request).Kind==CameraReferenceKind.Refused,"mismatch consumes");
        Console.WriteLine($"EFP_PROJECTION_TRANSITION_SELFCHECK_PASS ({checks} assertions)");
    }
}
