using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class PosedIntervalFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Posed interval: "+why);}
        var bind=Matrix4x4.CreateTranslation(2,-3,1);
        Expect(PosedIntervalReference.BindRadius(new(1,2,-1),bind,out double r)&&r>=4&&r<4.00001,"signed bind");
        Expect(!PosedIntervalReference.BindRadius(new(float.NaN,0,0),bind,out _),"nonfinite bind input");
        var path=new PoseRangeLink[]{new(7,12,11,0,new(2,3)),new(7,11,0,0,new(4,2))};
        int work=0;
        Expect(PosedIntervalReference.PathRadius(r,path,12,7,ref work,10,out double b)&&b>=32&&b<32.00001,"leaf then parent");
        Expect(PosedIntervalReference.WeightedRadius(new[]{b,12d},1.000005,0,out double weighted)&&weighted>=b*1.000005,"actual weight excess");
        Expect(PosedIntervalReference.WeightedRadius(new[]{b,12d},1,0.25,out double reserve)&&reserve>=b+.25,"declared numeric reserve");
        work=0;Expect(!PosedIntervalReference.PathRadius(r,path,12,7,ref work,1,out _),"budget");
        work=0;Expect(!PosedIntervalReference.PathRadius(r,path,12,8,ref work,10,out _),"wrong owner");
        work=0;Expect(!PosedIntervalReference.PathRadius(r,path.AsSpan(0,1),12,7,ref work,10,out _),"truncated chain");
        path[1]=path[1] with { Missing=1 };
        work=0;Expect(!PosedIntervalReference.PathRadius(r,path,12,7,ref work,10,out _),"missing channel");
        Expect(!PosedIntervalReference.WeightedRadius(new[]{1d},1,double.NaN,out _),"invalid reserve");
        Expect(!PosedIntervalReference.WeightedRadius(new[]{32768d},2,0,out _),"overflow");
        // Interior rotations and translations, not only endpoints.
        for(int i=0;i<=256;i++)
        {
            float t=i/256f;
            var p=Vector3.Transform(new(1,2,-1),bind);
            p=Vector3.Transform(p*3,Quaternion.CreateFromAxisAngle(Vector3.UnitZ,t*6.28f))+new Vector3(2*t,0,0);
            p=Vector3.Transform(p*2,Quaternion.CreateFromAxisAngle(Vector3.UnitY,t*3.14f))+new Vector3(0,4*t,0);
            Expect(p.Length()<=b,"interior pose enclosure");
        }
        Console.WriteLine($"EFP_POSED_INTERVAL_SELFCHECK_PASS ({n} assertions, declared bounds only, no native authorization)");
    }
}
