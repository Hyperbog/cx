using System;
using CX.Services.WorldCollision;

internal static class AnimationTrackRangeFixture
{
    internal static void Check()
    {
        int n=0;
        void Expect(bool ok,string why){n++;if(!ok)throw new InvalidOperationException("Animation range: "+why);}
        var times=new[]{0f,1f,2f};int work=0;
        bool Range(float[] v,int width,bool bezier,float a,float b,float scale,out double r)
        {work=0;return AnimationTrackRange.Magnitude(times,v,width,bezier,a,b,scale,ref work,1000,out r);}
        Expect(Range(new[]{1f,-2f,100f},1,false,0,.5f,2,out var r)&&r>=4&&r<4.00001,"intersected segment");
        Expect(Range(new[]{1f,-2f,100f},1,false,3,4,1,out r)&&r>=100&&r<100.00001,"clamp end");
        Expect(Range(new[]{1f,-2f,100f},1,false,-2,-1,1,out r)&&r>=1&&r<1.00001,"clamp start");
        Expect(Range(new[]{0f,0f,8f,0f,-9f,0f,0f,0f,0f},1,true,0,.5f,1,out r)&&r>=9&&r<9.00001,"authored control overshoot");
        Expect(Range(new[]{1f,2f,3f,-4f,5f,6f,7f,8f,9f},3,false,0,.1f,-2,out r)&&r>=30&&r<30.00001,"vector hull and negative scale");
        Expect(!Range(new[]{1f,2f,3f},1,false,1,0,1,out _),"reversed interval");
        Expect(!Range(new[]{1f,float.NaN,3f},1,false,0,1,1,out _),"nonfinite key");
        Expect(!Range(new[]{1f,2f},1,false,0,1,1,out _),"malformed values");
        work=0;Expect(!AnimationTrackRange.Magnitude(new[]{0f,0f},new[]{1f,2f},1,false,0,1,1,ref work,100,out _),"duplicate time");
        work=0;Expect(!AnimationTrackRange.Magnitude(times,new[]{1f,2f,3f},1,false,0,1,1,ref work,5,out _),"work cap");
        work=0;Expect(AnimationTrackRange.RotationGain(new[]{0f,1f},new[]{0f,0f,0f,1f,1f,0f,0f,0f},ref work,100,out var g)&&g>=1&&g<1.00001,"unit slerp");
        work=0;Expect(AnimationTrackRange.RotationGain(new[]{0f},new[]{0f,0f,0f,1.1f},ref work,100,out g)&&g>1.8,"nonunit quaternion gain");
        work=0;Expect(!AnimationTrackRange.RotationGain(new[]{0f},new float[4],ref work,100,out _),"zero quaternion");
        Expect(AnimationTrackRange.Compose(new(3,2),new(4,.5),out var chain)&&chain.Translation>=11&&chain.Gain>=1,"parent child chain");
        Expect(AnimationTrackRange.Radius(chain,2,out r)&&r>=13&&r<13.00001,"local vertex radius");
        Expect(AnimationTrackRange.Compose(chain,new(2,1),out var attachment)&&AnimationTrackRange.Radius(attachment,1,out r)&&r>=14,"declared attachment anchor");
        Expect(ActorMotionReference.BlendRadius(new[]{2d,r},out var skin)&&skin==r,"declared common anchor skin influence");
        Expect(!AnimationTrackRange.Compose(new(0,32768),new(1,2),out _),"domain overflow");
        Console.WriteLine($"EFP_ANIMATION_TRACK_RANGE_SELFCHECK_PASS ({n} assertions, declared local ranges, no native authorization)");
    }
}
