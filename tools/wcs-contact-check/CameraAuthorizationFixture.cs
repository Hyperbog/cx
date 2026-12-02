using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class CameraAuthorizationFixture
{
    internal static void Check()
    {
        int checks=0;
        void Expect(bool ok,string label)
        {
            checks++;
            if (!ok) throw new InvalidOperationException("Camera authorization: "+label);
        }
        var gl=Matrix4x4.Identity; gl.M33=2; gl.M43=-1;
        var lens=Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI/3,1,.1f,100)*gl;
        CameraProjectionSample Sample(Vector3 eye,Matrix4x4 p)
            => new(eye,Matrix4x4.CreateTranslation(-eye),p);
        var obs=new CameraObservation(1,2,3,4,100);
        var req=new CameraReferenceRequest(obs,Sample(new(0,0,1),lens),
            Sample(new(1,0,1),lens),.01);
        var owner=new CameraAuthorizationOwner(9);
        var empty=Array.Empty<MotionTriangle>();
        var wall=new MotionTriangle(new(.5f,-2,-2),new(.5f,2,-2),new(.5f,0,3));
        bool Finish(GeometryRevision t,MotionTriangle[]? tris=null,GeometryGap gaps=0,
            long until=101,float bounds=10)
            => owner.Finish(t,until,new(-bounds),new(bounds),tris??empty,gaps);
        CameraReferenceDecision Run(CameraReferenceRequest r,MotionTriangle[]? tris=null,
            GeometryGap gaps=0,float bounds=10)
        {
            var t=owner.Begin(r);
            Expect(t!=default && Finish(t,tris,gaps,bounds:bounds),"capture completion");
            return owner.Review(r);
        }
        Expect(default(CameraReferenceDecision).Kind==CameraReferenceKind.Refused,"default refused");
        Expect(owner.Review(req).Kind==CameraReferenceKind.Refused,"no capture");
        var a=owner.Begin(req);
        Expect(a.Session==9 && a.Scene==1,"scope");
        Expect(Finish(a),"finish");
        Expect(!Finish(a),"duplicate finish");
        var d=owner.Review(req);
        Expect(d.Kind==CameraReferenceKind.ClearReference && d.Revision==a,"exact reference");
        Expect(owner.Review(req).Kind==CameraReferenceKind.Refused,"one shot");
        a=owner.Begin(req);
        var b=owner.Begin(req);
        Expect(b.Revision>a.Revision && !Finish(a) && Finish(b),"fresh capture");
        Expect(owner.Review(req).Revision==b,"fresh identity");
        foreach(var changed in new[]{
            req with { Observation=obs with { Scene=2 } },
            req with { Observation=obs with { Actor=5 } },
            req with { Observation=obs with { Camera=5 } },
            req with { Observation=obs with { Frame=5 } },
            req with { Observation=obs with { Tick=101 } },
            req with { Finish=Sample(Vector3.One,lens) },
            req with { Skin=.02 } })
        {
            Expect(Finish(owner.Begin(req)),"fresh scope");
            Expect(owner.Review(changed).Kind==CameraReferenceKind.Refused,"mismatch");
            Expect(owner.Review(req).Kind==CameraReferenceKind.Refused,"mismatch consumes");
        }
        Expect(Finish(owner.Begin(req)),"before invalidate");
        owner.Invalidate();
        Expect(owner.Review(req).Kind==CameraReferenceKind.Refused,"invalidation");
        a=owner.Begin(req);
        Expect(!Finish(a,until:100) && !Finish(a),"failed completion");
        Expect(owner.Review(req).Kind==CameraReferenceKind.Refused,"failed completion refuses");
        Expect(owner.Begin(req with { Observation=obs with { Tick=99 } })==default,"regressed clock");
        Expect(owner.Begin(req with { Observation=obs with { Camera=0 } })==default,"invalid camera");
        Expect(Run(req,new[]{wall}).Kind==CameraReferenceKind.Contact,"continuous wall");
        var initial=req with { Start=Sample(new(.5f,0,1),lens) };
        Expect(Run(initial,new[]{wall}).Kind==CameraReferenceKind.Contact,"initial overlap");
        foreach(GeometryGap gap in Enum.GetValues<GeometryGap>())
            if(gap!=0)
            {
                d=Run(req,gaps:gap);
                Expect(d.Kind==CameraReferenceKind.GeometryUnknown &&
                    d.GeometryReason==GeometrySweepReason.Incomplete,"gap: "+gap);
            }
        d=Run(req,bounds:1);
        Expect(d.Kind==CameraReferenceKind.GeometryUnknown &&
            d.GeometryReason==GeometrySweepReason.OutsideCoverage,"reserve coverage");
        d=Run(req,new[]{new MotionTriangle(Vector3.Zero,Vector3.Zero,Vector3.Zero)});
        Expect(d.Kind==CameraReferenceKind.GeometryUnknown &&
            d.GeometryReason==GeometrySweepReason.InvalidTriangle,"malformed triangle");
        var wider=Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI/2,1,.1f,100)*gl;
        Expect(Run(req with { Finish=Sample(req.Finish.Eye,wider) }).Kind==
            CameraReferenceKind.ProjectionUnresolved,"lens change");
        var view=Matrix4x4.CreateTranslation(-req.Finish.Eye)*Matrix4x4.CreateRotationZ(.5f);
        Expect(Run(req with { Finish=req.Finish with { View=view } }).Kind==
            CameraReferenceKind.ProjectionUnresolved,"basis change");
        Expect(Run(req with { Skin=-1 }).Kind==CameraReferenceKind.InvalidProjection,"negative skin");
        Expect(Run(req with { Start=Sample(req.Start.Eye,Matrix4x4.Identity) }).Kind==
            CameraReferenceKind.InvalidProjection,"orthographic");
        var invalid=lens; invalid.M33=float.NaN;
        // NaN equality is not a valid request identity: either refusal path is safe.
        var bad=req with { Start=Sample(req.Start.Eye,invalid) };
        d=Run(bad);
        Expect(d.Kind==CameraReferenceKind.InvalidProjection || d.Kind==CameraReferenceKind.Refused,
            "nonfinite matrix refuses");
        Expect(Run(req).Kind==CameraReferenceKind.ClearReference,"fresh recovery");
        Console.WriteLine($"EFP_CAMERA_AUTHORIZATION_SELFCHECK_PASS ({checks} assertions)");
    }
}
