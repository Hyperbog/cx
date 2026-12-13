using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class CameraViewSweepFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Camera view sweep: "+why);}
        Matrix4x4 Lens(float near,float x,float y)=>new(1/x,0,0,0,0,1/y,0,0,0,0,-(100+near)/(100-near),-1,
            0,0,-200*near/(100-near),0);
        CameraProjectionSample Pose(Vector3 eye,float yaw,float pitch=0,float near=.1f,float x=.4f,float y=.4f,
            float sx=1,float sy=1)
        {
            // At yaw/pitch zero forward is -Y; yaw rotates about Z.
            var q=Quaternion.CreateFromAxisAngle(Vector3.UnitZ,yaw*MathF.PI/180)*
                Quaternion.CreateFromAxisAngle(Vector3.UnitX,(-90+pitch)*MathF.PI/180);
            return new(eye,Matrix4x4.CreateTranslation(-eye)*Matrix4x4.CreateFromQuaternion(Quaternion.Conjugate(q))*
                Matrix4x4.CreateScale(sx,sy,1),Lens(near,x,y));
        }
        var rev=new GeometryRevision(1,2,1);
        var store=new CameraSpatialStore(1,2,new(-8),new(8));
        SpatialTriangle wall=new(9,90,0,new(new(-3,0,-2),new(3,0,-2),new(0,0,3)),0);
        Expect(store.Reset(rev,new[]{wall},GeometryGap.Material),"world");
        var scratch=new SpatialTriangle[64];Vector3 eye=new(0,.07f,0);
        const CameraViewPath arc=CameraViewPath.DeclaredCornerArc,all=CameraViewPath.AllAnglesLinearLensScale;
        CameraViewSweepResult Run(CameraProjectionSample a,CameraProjectionSample b,CameraViewPath path=arc,int budget=65536)=>
            CameraViewSweepReference.Review(store,rev,a,b,path,0,scratch,budget);
        var a=Pose(eye,-80);var b=Pose(eye,80);
        Expect(Run(a,a).Kind==CameraViewSweepKind.NoCandidateContact&&
            Run(b,b).Kind==CameraViewSweepKind.NoCandidateContact,"clear endpoints");
        Expect(Run(a,b).Kind==CameraViewSweepKind.PotentialContact,"interior yaw contact");
        var awayA=Pose(eye,155);var awayB=Pose(eye,205);
        Expect(Run(awayA,awayB).Kind==CameraViewSweepKind.NoCandidateContact,"directional turn");
        Expect(Run(awayA,awayB,all).Kind==CameraViewSweepKind.PotentialContact,"all-angle insufficient");
        var far=new Vector3(0,.4f,0);
        var turn=Run(Pose(far,0),Pose(far,170,45),all);
        Expect(turn.Kind==CameraViewSweepKind.NoCandidateContact&&turn.Blockers!=0&&turn.Gaps!=0,"all-angle combined");
        Expect(Run(Pose(far,0,-60),Pose(far,0,60)).Kind==CameraViewSweepKind.NoCandidateContact,"pitch");
        Expect(Run(Pose(far,0),Pose(far+Vector3.UnitX,150,30),all).Kind==CameraViewSweepKind.NoCandidateContact,"moving eye");
        Expect(Run(Pose(far,0),Pose(far,0,near:.5f),all).Kind==CameraViewSweepKind.PotentialContact,"near expansion");
        Expect(Run(Pose(far,0),Pose(far,0,x:5),all).Kind==CameraViewSweepKind.PotentialContact,"fov expansion");
        var p=Pose(far,0,near:.1f,x:4,y:.5f,sx:2,sy:2);
        var q=Pose(far,0,near:.4f,x:.25f,y:.5f,sx:.5f,sy:.5f);
        Expect(CameraProjectionTransition.TryScaledReserve(p,q,0,out double radius),"scaled mixed transition");
        for(int i=0;i<=32;i++)
        {
            double t=i/32d,near=.1+.3*t,x=4-3.75*t,s=2-1.5*t;
            if(radius<near*Math.Sqrt(1+(x*x+.25)/(s*s)))throw new InvalidOperationException("mixed lens not enclosed");
        }
        Expect(Run(p,q,all).Kind==CameraViewSweepKind.PotentialContact,"mixed scale and lens reserve");
        var scaled=Pose(far,0,x:1,sx:.25f);
        Expect(Run(Pose(far,0,x:1,sx:2),scaled,all).Kind==CameraViewSweepKind.PotentialContact,"viewport scale change");
        Expect(Run(a,b,CameraViewPath.Unspecified).Kind==CameraViewSweepKind.Unknown,"no implicit path");
        Expect(Run(a,b,arc,1).Kind==CameraViewSweepKind.Unknown,"budget");
        var reflected=p with { View=Matrix4x4.CreateTranslation(-far)*Matrix4x4.CreateScale(-1,1,1) };
        Expect(Run(p,reflected,all).Kind==CameraViewSweepKind.Unknown,"reflection");
        var invalid=q.Projection;invalid.M31=.2f;
        Expect(Run(p,q with { Projection=invalid },all).Kind==CameraViewSweepKind.Unknown,"asymmetric refused");
        Expect(Run(Pose(new(0,7.95f,0),0),Pose(new(0,7.95f,0),180),all).Kind==CameraViewSweepKind.Unknown,"coverage");
        rev=rev with { Revision=2 };
        Expect(store.Reset(rev,new[]{wall},GeometryGap.Transform),"incomplete inventory");
        Expect(Run(a,b).Kind==CameraViewSweepKind.Unknown,"transform gap");
        store.Invalidate();
        Expect(Run(a,b).Kind==CameraViewSweepKind.Unknown,"stale");
        Console.WriteLine($"EFP_CAMERA_VIEW_SWEEP_REFERENCE_PASS ({n} assertions, two declared paths, no authorization)");
    }
}
