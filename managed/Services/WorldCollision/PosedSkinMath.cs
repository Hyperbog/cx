#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

// CPU reference for the renderer's positive-weight matrix blend. No
// normalization or substitution of an authored bone table for arena bytes.
// Not a GPU rounding bound or an animation interpolation certificate.
internal static class PosedSkinMath
{
    internal static bool Transform(Vector3 rest,uint slots,Vector4 weights,
        ReadOnlySpan<Matrix4x4> palette,Matrix4x4 world,out Vector3 position)
    {
        position=default;
        if(!FiniteWallFace.Finite(rest)||palette.Length!=64||!Affine(world))return false;
        Vector4 sum=default;
        double total=0;
        for(int i=0;i<4;i++)
        {
            float weight=weights[i];
            if(!float.IsFinite(weight)||weight<0)return false;
            if(weight==0)continue;
            int slot=(int)((slots>>(8*i))&255);
            if(slot>=palette.Length||!Affine(palette[slot]))return false;
            sum+=Vector4.Transform(new Vector4(rest,1),palette[slot])*weight;
            total+=weight;
        }
        if(Math.Abs(total-1)>1e-5)return false;
        Vector4 p=Vector4.Transform(sum,world);
        position=new(p.X,p.Y,p.Z);
        return FiniteWallFace.Finite(position)&&float.IsFinite(p.W);
    }
    private static bool Affine(Matrix4x4 m)=>m.M14==0&&m.M24==0&&m.M34==0&&m.M44==1&&
        FiniteWallFace.Finite(new(m.M11,m.M12,m.M13))&&FiniteWallFace.Finite(new(m.M21,m.M22,m.M23))&&
        FiniteWallFace.Finite(new(m.M31,m.M32,m.M33))&&FiniteWallFace.Finite(m.Translation);
}
#endif
