using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class CameraAnimationFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Camera animation: "+why);}
        var rev=new GeometryRevision(1,2,1);
        var world=new CameraSpatialStore(1,2,new(-8),new(8));
        SpatialTriangle wall=new(9,90,0,new(new(-5,0,-2),new(5,0,-2),new(0,0,5)),0);
        Expect(world.Reset(rev,new[]{wall},GeometryGap.Material),"world");
        Vector3 root=new(0,.75f,0);
        CameraProjectionSample Eye(Vector3 at)
        {
            const float near=.125f,far=100;
            return new(at,Matrix4x4.CreateTranslation(-at),
                new(2,0,0,0,0,2,0,0,0,0,-(far+near)/(far-near),-1,0,0,-2*far*near/(far-near),0));
        }
        var start=Eye(root+new Vector3(0,-.125f,0));
        var reach=new DeclaredEyeReach(.05,.2,.2,.05,false,0);
        var d=new DeclaredCameraAnimation(new(1,2,1,1,1),new(root,root,root,root),reach,start,start,0,0);
        var scratch=new SpatialTriangle[64];
        CameraAnimationResult Run(DeclaredCameraAnimation request,int budget=65536)=>
            CameraAnimationReference.Review(world,rev,request,scratch,budget);
        var clear=Run(d);
        Expect(clear.Contact==0&&clear.EyeRadius>=.3&&clear.SweptRadius>clear.EyeRadius&&clear.Blockers!=0,"declared clear");
        Expect((Run(d with { Reach=reach with { Head=.65 } }).Contact&UnifiedSweepContact.PotentialInitial)!=0,
            "stationary root, larger permitted lunge");
        Expect((Run(d with { Reach=reach with { Fallback=.7 } }).Contact&UnifiedSweepContact.PotentialInitial)!=0,
            "fallback branch");
        Expect((Run(d with { Reach=reach with { Presentation=.6 } }).Contact&UnifiedSweepContact.PotentialInitial)!=0,
            "presentation carry");
        Expect((Run(d with { Reach=reach with { JumpAdjusted=true,JumpHeight=.7 } }).Contact&
            UnifiedSweepContact.PotentialInitial)!=0,"jump height replacement");
        Expect((Run(d with { Residual=.4 }).Contact&UnifiedSweepContact.PotentialInitial)!=0,"residual route");
        var curve=new MotionCubic(root,root-Vector3.UnitY,root-Vector3.UnitY,root);
        Expect((Run(d with { Root=curve }).Contact&UnifiedSweepContact.PotentialInitial)!=0,"nonlinear root reserve");
        var end=root-2*Vector3.UnitY;
        var travel=new MotionCubic(root,root+(end-root)/3,root+2*(end-root)/3,end);
        Expect((Run(d with { Root=travel,Finish=Eye(end+new Vector3(0,-.125f,0)) }).Contact&
            UnifiedSweepContact.PotentialImpact)!=0,"between clear endpoints");
        Expect(Run(d with { Start=Eye(root+Vector3.UnitY) }).Contact==UnifiedSweepContact.Unknown,"sample contradicts range");
        Expect(Run(d with { Reach=reach with { Head=double.NaN } }).Contact==UnifiedSweepContact.Unknown,"invalid head");
        Expect(Run(d with { Reach=reach with { JumpHeight=1 } }).Contact==UnifiedSweepContact.Unknown,"undeclared jump");
        Expect(Run(d with { Key=d.Key with { Pose=0 } }).Contact==UnifiedSweepContact.Unknown,"identity");
        Expect(Run(d,1).Contact==UnifiedSweepContact.Unknown,"budget");
        Expect(Run(d with { Residual=20 }).Contact==UnifiedSweepContact.Unknown,"coverage");
        rev=rev with { Revision=2 };
        Expect(world.Reset(rev,new[]{wall},GeometryGap.DrawBounds),"incomplete world");
        Expect(Run(d).Contact==UnifiedSweepContact.Unknown,"missing geometry");
        world.Invalidate();
        Expect(Run(d).Contact==UnifiedSweepContact.Unknown,"stale");
        Console.WriteLine($"EFP_CAMERA_ANIMATION_REFERENCE_PASS ({n} assertions, declared reach only, no authorization)");
    }
}
