using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class CameraSphereFixture
{
    internal static void Check()
    {
        int checks=0;
        void Expect(bool ok,string label)
        {
            checks++;
            if (!ok) throw new InvalidOperationException("Camera sphere: "+label);
        }
        // Unequal corner reaches: the furthest actual corner controls the reserve.
        Vector3[] corners={new(-.04f,-.03f,-.1f),new(.08f,-.03f,-.1f),
            new(.08f,.05f,-.1f),new(-.04f,.05f,-.1f)};
        Expect(CameraEnvelope.TryCreate(Vector3.Zero,corners,out var envelope),"asymmetric quad");
        Expect(envelope.TryRotationReserve(.01,out double r) &&
            Math.Abs(r-(Math.Sqrt(.08*.08+.05*.05+.1*.1)+.01))<1e-7,"maximum corner");
        Expect(!default(CameraEnvelope).TryRotationReserve(.01,out _),"invalid envelope");
        Expect(!envelope.TryRotationReserve(-.01,out _),"negative skin");
        Expect(!envelope.TryRotationReserve(double.NaN,out _),"invalid skin");
        var projection=Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI/3,16f/9,.1f,100f);
        // System.Numerics projection uses [0,1] depth; transform to GL [-1,1].
        var gl=Matrix4x4.Identity; gl.M33=2; gl.M43=-1;
        Expect(CameraEnvelope.TryProjected(Vector3.Zero,Matrix4x4.Identity,projection*gl,out var projected)
            && projected.TryRotationReserve(0,out double pr) &&
            Math.Abs(pr-.1*Math.Sqrt(1+Math.Pow(Math.Tan(Math.PI/6),2)*(1+Math.Pow(16d/9,2))))<1e-6,
            "GL reconstructed radius");

        var tri=new MotionTriangle(new(0,0,0),new(4,0,0),new(0,4,0));
        void Sweep(Vector3 a,Vector3 b,MotionTriangle t,EnvelopeContact expected,double at,string label)
        {
            var hit=CameraSphere.Sweep(a,b,.2,t,out double fraction);
            Expect(hit==expected,label+" status");
            if (expected!=EnvelopeContact.Invalid)
                Expect(Math.Abs(fraction-at)<2e-5,label+" fraction");
        }
        Sweep(new(1,1,1),new(1,1,-1),tri,EnvelopeContact.Impact,.4,"face");
        Sweep(new(1,1,-1),new(1,1,1),tri,EnvelopeContact.Impact,.4,"reverse face");
        Sweep(new(1,-1,0),new(1,1,0),tri,EnvelopeContact.Impact,.4,"edge");
        Sweep(new(-1,-1,0),new(1,1,0),tri,EnvelopeContact.Impact,(1-.2/Math.Sqrt(2))/2,"vertex");
        Sweep(new(1,1,.1f),new(1,1,1),tri,EnvelopeContact.InitialContact,0,"initial overlap");
        Sweep(new(5,5,1),new(5,5,-1),tri,EnvelopeContact.Clear,1,"finite miss");
        Sweep(new(1,1,.3f),new(2,1,.3f),tri,EnvelopeContact.Clear,1,"parallel clear");
        Sweep(new(1,1,1),new(1,1,1),tri,EnvelopeContact.Clear,1,"stationary clear");
        Sweep(new(1,1,1),new(1,1,-1),new(tri.A,tri.A,tri.C),EnvelopeContact.Invalid,0,"degenerate");
        Expect(CameraSphere.Sweep(Vector3.Zero,Vector3.One,double.NaN,tri,out _)==EnvelopeContact.Invalid,"invalid radius");
        foreach(int yaw in new[]{0,17,37,73,127,173})
        foreach(int tilt in new[]{0,29,71})
        {
            Quaternion q=Quaternion.CreateFromYawPitchRoll(yaw*MathF.PI/180,tilt*MathF.PI/180,.17f);
            Vector3 T(Vector3 p)=>Vector3.Transform(p,q)+new Vector3(145,45,4);
            MotionTriangle rotated=new(T(tri.A),T(tri.B),T(tri.C));
            Sweep(T(new(1,1,1)),T(new(1,1,-1)),rotated,EnvelopeContact.Impact,.4,"transformed face");
            Sweep(T(new(1,-1,0)),T(new(1,1,0)),rotated,EnvelopeContact.Impact,.4,"transformed edge");
            Sweep(T(new(5,5,1)),T(new(5,5,-1)),rotated,EnvelopeContact.Clear,1,"transformed miss");
        }
        Console.WriteLine($"EFP_CAMERA_SPHERE_SELFCHECK_PASS ({checks} assertions)");
    }
}
