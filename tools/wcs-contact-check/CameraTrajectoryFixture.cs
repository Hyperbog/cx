using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class CameraTrajectoryFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Camera trajectory: "+why);}
        var key=new CoordinatedKey(1,2,3,4,5);
        var rev=new GeometryRevision(5,2,1);Vector3 lo=new(-8),hi=new(8);
        var store=new CameraSpatialStore(5,2,lo,hi);
        MotionTriangle Plane(float y)=>new(new(-3,y,-2),new(3,y,-2),new(0,y,4));
        SpatialTriangle wall=new(9,90,0,Plane(0),0);
        Expect(store.Reset(rev,new[]{wall},GeometryGap.Material),"world");
        var root=new Vector3(0,.75f,0);
        CameraProjectionSample Eye(Vector3 eye,float turn=0,float near=.125f)=>
            new(eye,Matrix4x4.CreateTranslation(-eye)*Matrix4x4.CreateRotationY(turn),
                new(2,0,0,0,0,2,0,0,0,0,-(100+near)/(100-near),-1,0,0,-200*near/(100-near),0));
        var a=Eye(root);var b=Eye(root+new Vector3(0,-.0625f,0),.5f,.15f);
        var animation=new DeclaredCameraAnimation(new(5,2,11,1,1),new(root,root,root,root),
            new(.02,.1,.1,.02,false,0),a,b,.02,0);
        var scope=new CameraTrajectoryScope(key,1,rev,11,12,10,Environment.CurrentManagedThreadId,1,2);
        CoordinatedDriveReview drive=default;
        Expect(drive.Input(key,1,CoordinatedIntent.Active),"input");
        var view=new FinalCameraView(2,12,true,true,b);
        DeclaredObstacleMotion still=new(wall,wall.Triangle,ObstacleMotionPath.LinearVertices);
        var scratch=new SpatialTriangle[32];
        CameraTrajectoryResult Run(CameraTrajectoryScope s,DeclaredCameraAnimation d,FinalCameraView[] v,
            DeclaredObstacleMotion[] m,long frame=10,Vector3? finalRoot=null,int budget=65536)=>
            CameraTrajectoryReference.Review(store,lo,hi,s,drive,d,frame,finalRoot??root,v,m,scratch,budget);
        var clear=Run(scope,animation,[view,default,view],[still]);
        Expect(clear.Kind==CameraTrajectoryKind.DeclaredClear&&clear.Views==2&&clear.Blockers!=0&&
            clear.Legacy==LegacyCorrectionGroup.All&&!clear.EnforcementEnabled&&
            (clear.NativeGaps&MovementHandoffGap.RouteUnattested)!=0,"combined clear not authority");
        Expect(Run(scope,animation,[view],[still with { Finish=Plane(1.5f) }]).Kind==
            CameraTrajectoryKind.ReserveContact,"moving wall");
        Expect(Run(scope,animation with { Reach=animation.Reach with { Head=.8 } },[view],[still]).Kind==
            CameraTrajectoryKind.ReserveContact,"animation reach");
        Expect(Run(scope,animation,[view,view with { Projection=a }],[still]).Gaps==
            CameraTrajectoryGap.FinalView,"second view differs");
        Expect(Run(scope,animation,[view with { Camera=13 }],[still]).Kind==CameraTrajectoryKind.Unknown,"wrong camera");
        Expect(Run(scope,animation,[view with { Perspective=false }],[still]).Kind==CameraTrajectoryKind.Unknown,"ortho");
        Expect(Run(scope,animation,[default],[still]).Kind==CameraTrajectoryKind.Unknown,"no world view");
        Expect(Run(scope,animation,[view],[still],11).Kind==CameraTrajectoryKind.Unknown,"wrong frame");
        Expect(Run(scope with { Thread=0 },animation,[view],[still]).Kind==CameraTrajectoryKind.Unknown,"thread");
        Expect(Run(scope with { Body=99 },animation,[view],[still]).Kind==CameraTrajectoryKind.Unknown,"body");
        Expect(Run(scope,animation,[view],[still],finalRoot:root+Vector3.UnitX).Gaps==
            CameraTrajectoryGap.NativeObservation,"root mismatch");
        Expect(Run(scope,animation,[view],[]).Gaps==CameraTrajectoryGap.Geometry,"missing face");
        Expect(Run(scope,animation,[view],[still],budget:2).Kind==CameraTrajectoryKind.Unknown,"budget");
        var walk=new WalkBoundary(root,root,0,0,0,0,0,0);
        Expect(drive.Sample(key,walk with { Correction=512 },0)&&drive.Sample(key,walk,0)&&
            Run(scope,animation,[view],[still]).Gaps==CameraTrajectoryGap.NativeObservation,"retained takeover");
        Expect(drive.Input(key,2,CoordinatedIntent.Released)&&Run(scope,animation,[view],[still]).Kind==
            CameraTrajectoryKind.Unknown,"old input");
        Expect(Run(scope with { Input=2 },animation,[view],[still]).Kind==CameraTrajectoryKind.DeclaredClear,
            "new declared scope, still not authority");
        store.Invalidate();
        Expect(Run(scope with { Input=2 },animation,[view],[still]).Kind==CameraTrajectoryKind.Unknown,"stale");
        Expect(!default(CameraTrajectoryResult).EnforcementEnabled&&default(CameraTrajectoryResult).Blockers!=0,
            "default retains blockers");
        Console.WriteLine($"EFP_CAMERA_TRAJECTORY_REFERENCE_PASS ({n} assertions, combined declared interval, no authorization)");
    }
}
