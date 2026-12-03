using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class CameraDynamicFixture
{
    internal static void Check()
    {
        int checks=0;
        void Expect(bool ok,string label)
        {
            checks++;
            if (!ok) throw new InvalidOperationException("Dynamic reserve: "+label);
        }
        MotionTriangle Plane(float x)=>new(new(x,-1,-1),new(x,1,-1),new(x,0,1));
        var a=Plane(-1); var b=Plane(1);
        var eye=Vector3.Zero;
        Expect(CameraSphere.Sweep(eye,eye,.1,a,out _)==EnvelopeContact.Clear &&
            CameraSphere.Sweep(eye,eye,.1,b,out _)==EnvelopeContact.Clear,"clear endpoints");
        Expect(CameraSphere.Sweep(eye,eye,.1,Plane(0),out _)==EnvelopeContact.InitialContact,
            "intermediate contact");
        Expect(CameraDynamicReserve.ReviewLinearVertices(eye,eye,.1,a,b)==
            DynamicReserveKind.PotentialContact,"moving obstacle reserve");
        Expect(CameraDynamicReserve.ReviewLinearVertices(eye,eye,.1,Plane(5),Plane(6))==
            DynamicReserveKind.ClearReference,"distant moving obstacle");
        Expect(CameraDynamicReserve.ReviewLinearVertices(eye,new(1,0,0),.1,Plane(2),Plane(2))==
            DynamicReserveKind.ClearReference,"stationary distant obstacle");
        Expect(CameraDynamicReserve.ReviewLinearVertices(eye,new(3,0,0),.1,Plane(2),Plane(2))==
            DynamicReserveKind.PotentialContact,"stationary collision");
        Expect(CameraDynamicReserve.ReviewLinearVertices(eye,eye,.1,a,new(b.A,b.A,b.C))==
            DynamicReserveKind.Unknown,"degenerate endpoint");
        Expect(CameraDynamicReserve.ReviewLinearVertices(eye,eye,double.NaN,a,b)==
            DynamicReserveKind.Unknown,"invalid radius");
        Expect(CameraDynamicReserve.ReviewLinearVertices(eye,eye,.1,a,
            new(new(float.NaN,0,0),b.B,b.C))==DynamicReserveKind.Unknown,"nonfinite vertex");
        // Independently evaluate exact time samples of translating and
        // deforming triangles. A sampled hit cannot coexist with ClearReference.
        var random=new Random(413);
        for(int i=0;i<200;i++)
        {
            Vector3 V()=>new((float)(random.NextDouble()*4-2),
                (float)(random.NextDouble()*4-2),(float)(random.NextDouble()*4-2));
            var s=new MotionTriangle(V(),V(),V()); var e=new MotionTriangle(V(),V(),V());
            var p=V(); var q=V();
            var result=CameraDynamicReserve.ReviewLinearVertices(p,q,.15,s,e);
            bool hit=false;
            for(int j=0;j<=32;j++)
            {
                float t=j/32f;
                var tri=new MotionTriangle(Vector3.Lerp(s.A,e.A,t),Vector3.Lerp(s.B,e.B,t),
                    Vector3.Lerp(s.C,e.C,t));
                var c=Vector3.Lerp(p,q,t);
                var contact=CameraSphere.Sweep(c,c,.15,tri,out _);
                if (contact==EnvelopeContact.InitialContact) hit=true;
            }
            Expect(!hit || result!=DynamicReserveKind.ClearReference,"sampled moving contact "+i);
        }
        Console.WriteLine($"EFP_DYNAMIC_RESERVE_SELFCHECK_PASS ({checks} assertions)");
    }
}
