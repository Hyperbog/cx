using System;
using System.Numerics;
using System.Threading;
using CX.Services.WorldCollision;

internal static class CameraLifetimeFixture
{
    internal static void Check()
    {
        int checks=0;
        void Expect(bool ok,string label)
        {
            checks++;
            if (!ok) throw new InvalidOperationException("Camera lifetime: "+label);
        }
        var obs=new CameraObservation(0x100001,0x100002,0x100003,4,100);
        var identity=new CameraNativeIdentity(obs,1,2,3,4,5,6,7,Vector3.Zero);
        var lens=Matrix4x4.CreatePerspectiveFieldOfView(1,1,.1f,100);
        var gl=Matrix4x4.Identity; gl.M33=2; gl.M43=-1; lens*=gl;
        var sample=new CameraProjectionSample(Vector3.Zero,Matrix4x4.Identity,lens);
        var req=new CameraReferenceRequest(obs,sample,sample,0);
        var gate=new CameraReferenceLifetime(19);
        var empty=Array.Empty<MotionTriangle>();
        bool Finish(GeometryRevision t,CameraNativeIdentity i,GeometryGap gaps=0)
            => gate.Finish(t,i,new(-10),new(10),empty,gaps);
        GeometryRevision Ready()
        {
            var t=gate.Begin(identity,req);
            Expect(t!=default && Finish(t,identity),"fresh capture");
            return t;
        }
        bool Refused(GeometryRevision t,CameraNativeIdentity i,CameraReferenceRequest r)
            => gate.Review(t,i,r).Kind==CameraReferenceKind.Refused;
        Expect(!default(CameraNativeIdentity).Valid,"default identity");
        Expect(gate.Begin(default,req)==default,"no native scope");
        var a=Ready();
        Expect(gate.Review(a,identity,req).Kind==CameraReferenceKind.ClearReference,"exact reference");
        Expect(Refused(a,identity,req),"single consumption");
        a=Ready(); var b=Ready();
        Expect(a!=b && Refused(a,identity,req),"old ticket cannot review new capture");
        Expect(Refused(b,identity,req),"stale attempt retires current capture");
        a=Ready(); Expect(gate.Invalidate() && Refused(a,identity,req),"mutation invalidation");
        foreach(var i in new[]{
            identity with { Module=11 },identity with { Area=12 },
            identity with { Player=13 },identity with { Camera=14 },identity with { Body=15 },
            identity with { AreaId=16 },identity with { PlayerId=17 },
            identity with { Root=Vector3.One },
            identity with { Observation=obs with { Scene=0x200001 } },
            identity with { Observation=obs with { Actor=0x200002 } },
            identity with { Observation=obs with { Camera=0x200003 } },
            identity with { Observation=obs with { Frame=5 } },
            identity with { Observation=obs with { Tick=101 } } })
        {
            a=gate.Begin(identity,req);
            Expect(a!=default && !Finish(a,i),"identity changed during capture");
            Expect(Refused(a,identity,req),"failed completion consumed");
            a=Ready();
            Expect(Refused(a,i,req),"identity changed after capture");
            Expect(Refused(a,identity,req),"failed review consumed");
        }
        a=Ready();
        bool wrongThread=false;
        var thread=new Thread(()=>wrongThread=Refused(a,identity,req) && !gate.Invalidate());
        thread.Start(); thread.Join();
        Expect(wrongThread,"cross-thread refusal");
        Expect(gate.Review(a,identity,req).Kind==CameraReferenceKind.ClearReference,"owner thread only");
        a=gate.Begin(identity,req);
        Expect(Finish(a,identity,GeometryGap.Dynamic),"incomplete capture recorded");
        Expect(gate.Review(a,identity,req).Kind==CameraReferenceKind.GeometryUnknown,"gap preserved");
        a=Ready();
        Expect(Refused(a,identity,req with { Skin=.1 }),"publication request mismatch");
        var later=identity with { Observation=obs with { Frame=5,Tick=101 } };
        var lr=req with { Observation=later.Observation };
        a=gate.Begin(later,lr);
        Expect(a!=default && Finish(a,later),"new observation");
        Expect(gate.Review(a,later,lr).Kind==CameraReferenceKind.ClearReference,"new frame");
        Expect(gate.Begin(identity,req)==default,"regressed observation");
        Console.WriteLine($"EFP_CAMERA_LIFETIME_SELFCHECK_PASS ({checks} assertions)");
    }
}
