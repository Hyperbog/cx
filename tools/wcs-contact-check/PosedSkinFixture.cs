using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class PosedSkinFixture
{
    internal static void Check()
    {
        int checks=0;
        void Expect(bool ok,string why){checks++;if(!ok)throw new InvalidOperationException("Posed skin: "+why);}
        Span<Matrix4x4> p=stackalloc Matrix4x4[64];p.Fill(Matrix4x4.Identity);
        p[1]=Matrix4x4.CreateTranslation(4,0,0);p[2]=Matrix4x4.CreateTranslation(0,8,0);
        var w=Matrix4x4.CreateTranslation(10,20,30);
        uint slots=1u|(2u<<8);
        Expect(PosedSkinMath.Transform(Vector3.One,slots,new(.25f,.75f,0,0),p,w,out var v)&&
            v==new Vector3(12,27,31),"two bone weighted world");
        Expect(!PosedSkinMath.Transform(Vector3.One,64,new(1,0,0,0),p,w,out _),"bad slot");
        Expect(!PosedSkinMath.Transform(Vector3.One,slots,new(.2f,.2f,0,0),p,w,out _),"bad total");
        Expect(!PosedSkinMath.Transform(Vector3.One,slots,new(1,-1,1,0),p,w,out _),"negative");
        Expect(!PosedSkinMath.Transform(Vector3.One,slots,new(float.NaN,0,0,0),p,w,out _),"nan");
        p[1].M44=0;
        Expect(!PosedSkinMath.Transform(Vector3.One,slots,new(1,0,0,0),p,w,out _),"nonaffine");
        Console.WriteLine($"EFP_POSED_SKIN_MATH_SELFCHECK_PASS ({checks} assertions, weighted arena slots, no native authorization)");
    }
}
