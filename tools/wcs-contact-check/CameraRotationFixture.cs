using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class CameraRotationFixture
{
    internal static void Check()
    {
        MotionTriangle wall=new(new(-2,0,-2),new(2,0,-2),new(0,0,3));
        Vector3 eye=new(0,.07f,0);
        CameraEnvelope Pose(float degrees,Vector3 at,float width=.04f)
        {
            var q=Quaternion.CreateFromAxisAngle(Vector3.UnitZ,degrees*MathF.PI/180f);
            Vector3[] local=[new(-width,-.1f,-.04f),new(width,-.1f,-.04f),
                new(width,-.1f,.04f),new(-width,-.1f,.04f)];
            for(int i=0;i<4;i++) local[i]=at+Vector3.Transform(local[i],q);
            Expect(CameraEnvelope.TryCreate(at,local,out var pose),"pose");
            return pose;
        }
        var a=Pose(-80,eye); var b=Pose(80,eye);
        Expect(a.SweepTriangle(wall.A,wall.B,wall.C,Vector3.Zero,out _)==EnvelopeContact.Clear &&
            b.SweepTriangle(wall.A,wall.B,wall.C,Vector3.Zero,out _)==EnvelopeContact.Clear,
            "both endpoints clear");
        Expect(a.SweepPose(b,wall)==PoseSweep.Contact,"interior angular collision");
        Expect(b.SweepPose(a,wall)==PoseSweep.Contact,"reverse angular collision");
        var awayA=Pose(155,eye); var awayB=Pose(205,eye);
        Expect(awayA.SweepPose(awayB,wall)==PoseSweep.Clear,"safe turn within old sphere bound");
        Expect(awayA.SweepPose(Pose(205,eye+new Vector3(.1f,0,0)),wall)==PoseSweep.Clear,
            "turn with translation");
        var wide=Pose(205,eye,.06f);
        Expect(awayA.SweepPose(wide,wall)==PoseSweep.Clear,"projection morph away from wall");
        var reverse=new MotionTriangle(wall.C,wall.B,wall.A);
        Expect(a.SweepPose(b,reverse)==PoseSweep.Contact,"winding independent");
        var window=CameraMotionWindow.Create(new(1,2,1),100,awayB,eye,
            new(-1,-1,-1),new(1,1,1),[wall],true)!;
        Expect(window.BridgeFailure(awayA)==null,"history bridge uses refined sweep");
        var crossed=CameraMotionWindow.Create(new(1,2,1),100,b,eye,
            new(-1,-1,-1),new(1,1,1),[wall],true)!;
        Expect(crossed.BridgeFailure(a)=="rotation_contact","history bridge detects interior impact");
        int exhausted=0;
        Expect(awayA.SweepPose(awayB,wall,ref exhausted)==PoseSweep.Unresolved,
            "budget exhaustion cannot authorize a pose");
        Expect(awayA.SweepPose(Pose(0,eye),wall)==PoseSweep.Contact,"endpoint penetration");
        Console.WriteLine("WCS_CAMERA_ROTATION_SELFCHECK_PASS");
    }
    private static void Expect(bool ok,string label)
    {
        if (!ok) throw new InvalidOperationException("Camera rotation: "+label);
    }
}
