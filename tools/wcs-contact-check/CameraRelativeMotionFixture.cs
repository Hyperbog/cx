using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class CameraRelativeMotionFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Relative motion: "+why);}
        var rev=new GeometryRevision(1,2,1);
        Vector3 lo=new(-8),hi=new(8);
        var store=new CameraSpatialStore(1,2,lo,hi);
        MotionTriangle Plane(float x)=>new(new(x,-2,-2),new(x,2,-2),new(x,0,2));
        SpatialTriangle door=new(9,90,0,Plane(-2),0),wall=new(10,100,0,Plane(2),0);
        Expect(store.Reset(rev,new[]{door,wall},GeometryGap.Material),"world");
        var scratch=new SpatialTriangle[8];
        var d=new DeclaredRelativeSweep(Vector3.Zero,Vector3.Zero,.1,1,2);
        DeclaredObstacleMotion m=new(door,Plane(3),ObstacleMotionPath.LinearVertices);
        DeclaredObstacleMotion s=new(wall,wall.Triangle,ObstacleMotionPath.LinearVertices);
        RelativeSweepResult Run(DeclaredRelativeSweep request,DeclaredObstacleMotion[] rows,int budget=65536)=>
            CameraRelativeMotionReference.Review(store,rev,lo,hi,request,rows,scratch,budget);
        var cross=Run(d,[m,s]);
        Expect(cross.Kind==RelativeSweepKind.PotentialContact&&cross.MovingContacts==1&&cross.FixedContacts==0&&
            cross.Faces==2&&cross.Blockers!=0,"incoming face outside local query");
        var together=Run(d with { Finish=5*Vector3.UnitX },[m,s]);
        Expect(together.Kind==RelativeSweepKind.PotentialContact&&together.MovingContacts==0&&together.FixedContacts==1,
            "same velocity separated, fixed wall hit");
        var both=Run(d with { Finish=3*Vector3.UnitX },[m,s]);
        Expect(both.MovingContacts==1&&both.FixedContacts==1,"multiple contacts retained");
        Expect(Run(d,[m with { Finish=Plane(-3) },s]).Kind==RelativeSweepKind.NoCandidateContact,"receding");
        Expect(Run(d,[m with { Finish=Plane(-2),Path=ObstacleMotionPath.BoundedDeviation,Deviation=2.1 },s])
            .MovingContacts==1,"declared curved door excursion");
        Expect(Run(d,[m with { Finish=new(new(-2,-2,-2),new(3,2,-2),new(3,0,2)) },s])
            .MovingContacts==1,"deforming vertices");
        Expect(Run(d,[s,m]).Kind==cross.Kind,"order independent");
        Expect(Run(d,[m]).Kind==RelativeSweepKind.Unknown,"missing");
        Expect(Run(d,[m,m]).Kind==RelativeSweepKind.Unknown,"duplicate");
        Expect(Run(d,[m with { Start=door with { Index=2 } },s]).Kind==RelativeSweepKind.Unknown,"wrong identity");
        Expect(Run(d,[m with { Start=door with { Triangle=Plane(-1) } },s]).Kind==RelativeSweepKind.Unknown,"wrong start");
        Expect(Run(d,[m with { Path=ObstacleMotionPath.Unspecified },s]).Kind==RelativeSweepKind.Unknown,"no inferred path");
        Expect(Run(d,[m with { Deviation=1 },s]).Kind==RelativeSweepKind.Unknown,"linear mismatch");
        Expect(Run(d,[m with { Finish=new(Vector3.Zero,Vector3.Zero,Vector3.Zero) },s]).Kind==
            RelativeSweepKind.Unknown,"malformed end");
        Expect(Run(d with { Until=1 },[m,s]).Kind==RelativeSweepKind.Unknown,"interval");
        Expect(Run(d,[m,s],1).Kind==RelativeSweepKind.Unknown,"budget");
        Expect(Run(d with { Radius=9 },[m,s]).Kind==RelativeSweepKind.Unknown,"coverage");
        rev=rev with { Revision=2 };
        Expect(store.Reset(rev,new[]{door,wall},GeometryGap.Transform),"incomplete");
        Expect(Run(d,[m,s]).Kind==RelativeSweepKind.Unknown,"transform gap");
        store.Invalidate();
        Expect(Run(d,[m,s]).Kind==RelativeSweepKind.Unknown,"stale");
        Console.WriteLine($"EFP_CAMERA_RELATIVE_MOTION_PASS ({n} assertions, declared interval, no authorization)");
    }
}
