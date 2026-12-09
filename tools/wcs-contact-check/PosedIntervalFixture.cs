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
        // A graft inherits the upper anchor scale; a rider's absolute
        // gain is independent of it, even for a zero-scale anchor.
        var anchor=new AnimationLinkRange(5,4);
        Expect(PosedIntervalReference.AttachmentRange(anchor,true,2,out var graft)&&
            graft.Translation>=5&&graft.Gain>=8&&graft.Gain<8.00001,"graft scale");
        Expect(PosedIntervalReference.AttachmentRange(anchor,false,2,out var rider)&&
            rider.Translation==5&&rider.Gain==2,"rider scale reset");
        Expect(PosedIntervalReference.AttachmentRange(new(5,0),false,2,out rider)&&
            rider.Gain==2,"no anchor scale division");
        Expect(!PosedIntervalReference.AttachmentRange(anchor,true,double.NaN,out _),"nonfinite attachment gain");
        Expect(!PosedIntervalReference.AttachmentRange(new(0,32768),true,2,out _),"attachment overflow");
        Expect(AnimationTrackRange.Radius(graft,3,out var gr)&&gr>=29,"graft final radius");
        Expect(AnimationTrackRange.Radius(rider,3,out var rr)&&rr>=11,"rider final radius");
        for(int i=0;i<=256;i++)
        {
            float t=i/256f;
            Vector3 origin=new(5*t,0,0),v=new(3,0,0);
            var rot=Quaternion.CreateFromAxisAngle(Vector3.UnitZ,t*6.28f);
            Expect((origin+Vector3.Transform(v*(8*t),rot)).Length()<=gr&&
                (origin+Vector3.Transform(v*2,rot)).Length()<=rr,"continuous declared attachment poses");
        }
        Console.WriteLine($"EFP_ATTACHMENT_INTERVAL_SELFCHECK_PASS (declared graft and rider bounds, no native authorization)");
        Console.WriteLine($"EFP_POSED_INTERVAL_SELFCHECK_PASS ({n} assertions, declared bounds only, no native authorization)");
    }
}
