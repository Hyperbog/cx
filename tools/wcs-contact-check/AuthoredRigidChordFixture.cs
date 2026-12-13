using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class AuthoredRigidChordFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Authored chord: "+why);}
        var times=new[]{0f,1f};var zero=new float[6];var identity=new[]{0f,0f,0f,1f,0f,0f,0f,1f};
        var half=new[]{0f,0f,0f,1f,0f,0f,1f,0f};
        bool Link(float[] p,float[] q,float from,float to,out AuthoredRigidLink l,int budget=1000)
        {int work=0;return AuthoredRigidChordRange.TryLink(times,p,times,q,from,to,ref work,budget,out l);}
        Expect(Link(zero,identity,0,1,out var still),"constant channels");
        Expect(AuthoredRigidChordRange.TryBound(2,new[]{still},out var r,out var d)&&r>=2&&d==0,"stationary");
        Expect(Link(new[]{0f,0f,0f,2f,0f,0f},identity,0,1,out var linear),"linear channels");
        Expect(AuthoredRigidChordRange.TryBound(1,new[]{linear},out r,out d)&&r>=3&&d==0,"affine has no curvature");
        Expect(Link(zero,half,0,.1f,out var turn),"turn segment");
        Expect(AuthoredRigidChordRange.TryBound(1,new[]{turn},out r,out d)&&d>=.125&&d<.126,"angular curvature");
        Vector3 End(float t)=>Vector3.Transform(Vector3.UnitX,Quaternion.Slerp(Quaternion.Identity,new(0,0,1,0),t));
        var start=End(0);var end=End(.1f);
        for(int i=0;i<=128;i++)
        {
            float u=i/128f;var error=Vector3.Distance(End(.1f*u),Vector3.Lerp(start,end,u));
            Expect(error<=d,"dense single-turn falsification");
        }
        Expect(Link(new[]{0f,0f,0f,1f,0f,0f},half,0,.1f,out var moving),"moving child");
        Expect(AuthoredRigidChordRange.TryBound(1,new[]{moving,turn},out r,out d)&&d>.125,"parent-child cross term");
        Vector3 Chain(float t)=>Vector3.Transform(End(t)+new Vector3(t,0,0),Quaternion.Slerp(Quaternion.Identity,new(0,0,1,0),t));
        start=Chain(0);end=Chain(.1f);
        for(int i=0;i<=128;i++)
        {
            float u=i/128f;Expect(Vector3.Distance(Chain(.1f*u),Vector3.Lerp(start,end,u))<=d,"dense chain falsification");
        }
        Expect(Link(zero,new[]{0f,0f,0f,1f,0f,0f,0f,-1f},0,1,out var sign)&&sign.AngularSpeed==0,"sign-equivalent keys");
        int w=0;
        Expect(!AuthoredRigidChordRange.TryLink(new[]{0f,.5f,1f},new float[9],times,identity,0,1,ref w,1000,out _),"split interior key");
        Expect(!Link(zero,new float[8],0,1,out _),"zero quaternion");
        Expect(!Link(zero,identity,1,0,out _),"reversed interval");
        Expect(!Link(zero,identity,0,1,out _,5),"budget");
        Expect(!Link(new[]{float.NaN,0,0,0,0,0},identity,0,1,out _),"nonfinite");
        Expect(!AuthoredRigidChordRange.TryBound(1,new[]{turn,still},out _,out _),"mixed interval");
        Expect(!AuthoredRigidChordRange.TryBound(1,Array.Empty<AuthoredRigidLink>(),out _,out _),"missing chain");
        Console.WriteLine($"EFP_AUTHORED_RIGID_CHORD_PASS ({n} assertions, ideal declared intervals only)");
    }
}
