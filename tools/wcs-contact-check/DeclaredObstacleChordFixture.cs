using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class DeclaredObstacleChordFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Obstacle chord: "+why);}
        MotionTriangle Plane(float x)=>new(new(x,-1,-1),new(x,1,-1),new(x,0,1));
        var a=Plane(1);var b=Plane(3);var p=Vector3.Zero;var q=new Vector3(2,0,0);
        DynamicReserveKind Review(Vector3 s,Vector3 e,MotionTriangle x,MotionTriangle y,
            double? cr=0,double? tr=0)=>DeclaredObstacleChordReference.Review(s,e,.1,x,y,cr,tr);
        Expect(CameraDynamicReserve.ReviewLinearVertices(p,q,.1,a,b)==DynamicReserveKind.PotentialContact,
            "old absolute motion inflation");
        Expect(Review(p,q,a,b)==DynamicReserveKind.ClearReference,"common translation cancels");
        Expect(Review(p,p,Plane(-1),a)==DynamicReserveKind.PotentialContact,"moving face crosses");
        Expect(Review(p,q,a,a)==DynamicReserveKind.PotentialContact,"static face crosses");
        Expect(Review(p,p,a,a)==DynamicReserveKind.ClearReference,"static separation");
        Expect(Review(p,p,a,a,0,1)==DynamicReserveKind.PotentialContact,"declared curved obstacle");
        Expect(Review(p,p,a,a,1,0)==DynamicReserveKind.PotentialContact,"declared curved center");
        Expect(Review(new(0,5,0),new(2,5,0),a,a)==DynamicReserveKind.ClearReference,"finite edge");
        Expect(Review(new(0,0,5),new(2,0,5),a,a)==DynamicReserveKind.ClearReference,"vertical separation");
        Expect(Review(p,q,a,b,null,0)==DynamicReserveKind.Unknown,"missing center interval");
        Expect(Review(p,q,a,b,0,null)==DynamicReserveKind.Unknown,"missing obstacle interval");
        Expect(Review(p,q,a,b,0,-1)==DynamicReserveKind.Unknown,"negative reserve");
        Expect(Review(p,q,a,b,0,double.NaN)==DynamicReserveKind.Unknown,"nonfinite reserve");
        Expect(Review(p,q,a,new(b.A,b.A,b.C))==DynamicReserveKind.Unknown,"degenerate face");
        Expect(Review(p,q,a,Plane(40000))==DynamicReserveKind.Unknown,"coordinate domain");
        var rng=new Random(644);
        for(int i=0;i<200;i++)
        {
            Vector3 V()=>new((float)(rng.NextDouble()*4-2),(float)(rng.NextDouble()*4-2),
                (float)(rng.NextDouble()*4-2));
            var s=new MotionTriangle(V(),V(),V());var e=new MotionTriangle(V(),V(),V());
            var x=V();var y=V();var bend=V()*.2f;var drift=V()*.2f;
            double L1(Vector3 v)=>Math.Abs((double)v.X)+Math.Abs((double)v.Y)+Math.Abs((double)v.Z);
            var result=Review(x,y,s,e,L1(bend)+1e-5,L1(drift)+1e-5);
            bool hit=false;
            for(int j=0;j<=64;j++)
            {
                float t=j/64f,k=4*t*(1-t);var d=drift*k;
                var tri=new MotionTriangle(Vector3.Lerp(s.A,e.A,t)+d,
                    Vector3.Lerp(s.B,e.B,t)+d,Vector3.Lerp(s.C,e.C,t)+d);
                var center=Vector3.Lerp(x,y,t)+bend*k;
                hit|=CameraSphere.Classify(center,center,.1,tri)==EnvelopeContact.InitialContact;
            }
            Expect(!hit||result!=DynamicReserveKind.ClearReference,"sampled curved contact "+i);
        }
        Console.WriteLine($"EFP_DECLARED_OBSTACLE_CHORD_PASS ({n} assertions, no physical or native authority)");
    }
}
