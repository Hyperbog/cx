using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class FloatContainmentFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Float containment: "+why);}
        double L1(Vector3 a,Vector3 b)=>Math.Abs((double)a.X-b.X)+Math.Abs((double)a.Y-b.Y)+Math.Abs((double)a.Z-b.Z);
        var random=new Random(9401);
        var palette=new Matrix4x4[64];Array.Fill(palette,Matrix4x4.Identity);
        for(int j=0;j<512;j++)
        {
            float F()=>random.Next(-10000,10001)*.0001f;
            var p=new Vector3(F(),F(),F());var origin=new Vector3(8192,4096,-2048);
            var world=Matrix4x4.CreateScale(1+F()*.5f)*Matrix4x4.CreateFromYawPitchRoll(F(),F(),F())*
                Matrix4x4.CreateTranslation(origin);
            palette[0]=Matrix4x4.CreateTranslation(2*F(),F(),F());
            palette[1]=Matrix4x4.CreateScale(.5f+Math.Abs(F()))*Matrix4x4.CreateTranslation(F(),F(),F());
            float w=.5f+F()*.49f;var weights=new Vector4(w,1f-w,0,0);
            if((j&7)==0)weights.Y+=.000004f;
            Expect(FloatContainment.SampleRadius(p,false,0,default,palette,world,origin,out double rigid)&&
                L1(Vector3.Transform(p,world),origin)<=rigid,"rounded rigid CPU transform");
            Expect(PosedSkinMath.Transform(p,0x100u,weights,palette,world,out var posed)&&
                FloatContainment.SampleRadius(p,true,0x100u,weights,palette,world,origin,out double skin)&&
                L1(posed,origin)<=skin,"weighted CPU sample with non-unit sum and world translation");
        }
        var cancellation=Matrix4x4.Identity;cancellation.M11=10000;cancellation.M21=-9999;
        var v=new Vector3(1,1,0);
        Expect(FloatContainment.SampleRadius(v,false,0,default,palette,cancellation,Vector3.Zero,out var c)&&
            c>=L1(Vector3.Transform(v,cancellation),Vector3.Zero),"large cancelled dot products");
        Expect(!FloatContainment.SampleRadius(v,true,0x100u,new(-1,2,0,0),palette,Matrix4x4.Identity,Vector3.Zero,out _),"negative weight");
        Expect(!FloatContainment.SampleRadius(v,false,0,default,palette,Matrix4x4.CreateScale(float.NaN),Vector3.Zero,out _),"nonfinite matrix");
        Expect(!FloatContainment.SampleRadius(v,false,0,default,palette,Matrix4x4.CreateScale(65536),Vector3.Zero,out _),"domain refusal");
        int work=0;
        float[] times={0,1,2};float[] keys={1,0,8,-2,-9,0,100,0,0};
        Expect(FloatContainment.TrackMagnitude(times,keys,1,true,0,.5f,-2,ref work,1000,out var hull)&&hull>=22&&hull<22.001,"Bezier rounded-control hull");
        for(int j=0;j<=512;j++)
        {
            float t=.5f*j/512,u=1-t,p0=1,p1=9,p3=-2,p2=-11;
            float x=(p0*u*u*u+3*p1*u*u*t+3*p2*u*t*t+p3*t*t*t)*-2;
            Expect(Math.Abs((double)x)<=hull,"authored cubic float evaluation");
        }
        work=0;Expect(!FloatContainment.TrackMagnitude(times,keys,1,true,0,.5f,1,ref work,1,out _),"track budget");
        Console.WriteLine($"EFP_FLOAT_CONTAINMENT_SELFCHECK_PASS ({n} assertions, conditional CPU arithmetic and track reference, no GPU or continuous authorization)");
    }
}
