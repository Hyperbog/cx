using System;
using System.Numerics;
using CX.Services.WorldCollision;

internal static class FinalViewEnvelopeFixture
{
    internal static void Check()
    {
        void Expect(bool ok,string why)
        { if(!ok)throw new InvalidOperationException("FinalViewEnvelope: "+why); }
        const float near=.125f,far=100f;
        var gl=new Matrix4x4(2,0,0,0,0,2,0,0,0,0,-(far+near)/(far-near),-1,0,0,-2*far*near/(far-near),0);
        var reversed=gl;
        reversed.M33=(float)(.5*((double)gl.M34-gl.M33));
        reversed.M43=(float)(.5*((double)gl.M44-gl.M43));
        var eye=new Vector3(2,3,4);
        var view=Matrix4x4.CreateTranslation(-eye);
        var tightLo=eye+new Vector3(-.07f,-.07f,-.14f);
        var tightHi=eye+new Vector3(.07f,.07f,0);
        Expect(FinalViewReview.CoversEffective(tightLo,tightHi,eye,view,reversed),"reversed near depth");
        var jitter=reversed;jitter.M31=.5f;
        Expect(!FinalViewReview.CoversEffective(tightLo,tightHi,eye,view,jitter),"jitter escapes source bounds");
        Expect(FinalViewReview.CoversEffective(eye-new Vector3(.2f),eye+new Vector3(.2f),eye,view,jitter),"jitter in expanded bounds");
        Expect(!FinalViewReview.CoversEffective(tightLo,tightHi,eye,view,gl),"GL convention refused");
        Expect(!FinalViewReview.CoversEffective(tightLo,tightHi,eye,default,reversed),"singular view refused");
        Expect(!FinalViewReview.CoversEffective(tightHi,tightLo,eye,view,reversed),"inverted region refused");
        var bad=reversed;bad.M11=float.NaN;
        Expect(!FinalViewReview.CoversEffective(tightLo,tightHi,eye,view,bad),"nonfinite projection refused");
        Expect(!FinalViewReview.CoversEffective(tightLo,tightHi,eye+Vector3.UnitX,view,reversed),"eye mismatch refused");
        var b=FinalViewReview.Assess(true,true,new GeometryRevision(1,2,3),GeometryGap.None,0,0);
        Expect(b==FinalViewBlocker.NativeUnattested,"mandatory authority refusal");
        Console.WriteLine("EFP_EFFECTIVE_ENVELOPE_REFERENCE_PASS (9 assertions, reversed-Z and jitter, no authority)");
    }
}
