#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal enum CameraTranslationKind { Unknown,InitialContact,Requested,Prefix,Tangent,NoCandidate }
internal readonly record struct CameraTranslationResult(CameraTranslationKind Kind,Vector3 Delta,
    EnvelopeContact RequestedContact,int Tests,int Work,GeometryGap Gaps)
{
    internal CameraRuntimeBlocker Blockers=>CameraRuntimeBlocker.NativeUnattested|
        CameraRuntimeBlocker.Incomplete;
}

// One fixed eye/near pyramid, stationary finite triangles, linear declared
// displacement. No dependence on body or equipment envelopes. Candidate
// absence is only about the observed inventory, never a native permit.
internal static class CameraTranslationReference
{
    private const GeometryGap Permanent=GeometryGap.SceneInventory|GeometryGap.Dynamic|GeometryGap.Material;
    private const float Limit=4096f;
    private const float Cushion=.002f; // reference numerical allowance, not a proven error bound
    private const int FaceLimit=32,PrefixSteps=8,AxisWork=32;
    private static bool Point(Vector3 p)=>FiniteWallFace.Finite(p)&&
        Math.Abs(p.X)<=Limit&&Math.Abs(p.Y)<=Limit&&Math.Abs(p.Z)<=Limit;
    private static double Norm2(Vector3 d)=>(double)d.X*d.X+(double)d.Y*d.Y+(double)d.Z*d.Z;
    private static double Error2(Vector3 a,Vector3 b)
    {
        double x=(double)a.X-b.X,y=(double)a.Y-b.Y,z=(double)a.Z-b.Z;
        return x*x+y*y+z*z;
    }

    // Double support bounds, outward float conversion. Query encloses
    // the padded swept hull; no sphere approximation in the narrowphase.
    internal static bool Bounds(in CameraEnvelope camera,Vector3 delta,float skin,out Vector3 lo,out Vector3 hi)
    {
        lo=hi=default;
        if(!Point(delta)||!float.IsFinite(skin)||skin<0||skin>1)return false;
        double pad=(double)(skin+Cushion)+Cushion;
        for(int i=0;i<3;i++)
        {
            if(!camera.TryAxisSupport(i,out double a,out double b))return false;
            double l=Math.BitDecrement(a+Math.Min(0d,delta[i])-pad);
            double h=Math.BitIncrement(b+Math.Max(0d,delta[i])+pad);
            if(l< -Limit||h>Limit||!double.IsFinite(l)||!double.IsFinite(h))return false;
            float x=(float)l,y=(float)h;
            lo[i]=x>l?MathF.BitDecrement(x):x;
            hi[i]=y<h?MathF.BitIncrement(y):y;
        }
        return true;
    }

    internal static CameraTranslationResult Unknown(GeometryGap gaps=0,int tests=0,int work=0,
        EnvelopeContact requested=EnvelopeContact.Invalid)=>
        new(CameraTranslationKind.Unknown,Vector3.Zero,requested,tests,work,gaps|Permanent);

    internal static CameraTranslationResult Review(CameraSpatialStore store,GeometryRevision revision,
        CameraEnvelope camera,Vector3 wish,float skin,Span<SpatialTriangle> scratch,int budget)
    {
        var gaps=Permanent;int work=0,tests=0;
        Vector3 best=Vector3.Zero;double length=Norm2(wish),score=length;
        var kind=CameraTranslationKind.NoCandidate;
        var requested=EnvelopeContact.Invalid;
        CameraTranslationResult Result(CameraTranslationKind k)=>new(k,
            k is CameraTranslationKind.Requested or CameraTranslationKind.Prefix or CameraTranslationKind.Tangent?best:Vector3.Zero,
            requested,tests,work,gaps);
        CameraTranslationResult Refuse()=>Unknown(gaps,tests,work,requested);
        if(revision==default||revision!=store.Revision||budget<=0||
            !Bounds(camera,wish,skin,out _,out _))return Refuse();
        EnvelopeContact Test(Vector3 d,Span<SpatialTriangle> output,List<MotionTriangle>? faces=null)
        {
            if(work>=budget){gaps|=GeometryGap.Budget;return EnvelopeContact.Invalid;}
            if(!Bounds(camera,d,skin,out var lo,out var hi))return EnvelopeContact.Invalid;
            tests++;
            var q=store.Query(revision,lo,hi,output,budget-work);
            work+=q.Work;gaps|=q.Gaps;
            if(q.Kind!=SpatialQueryKind.Candidates||(gaps&~Permanent)!=0)return EnvelopeContact.Invalid;
            bool initial=false,impact=false;
            foreach(ref readonly var item in output[..q.Count])
            {
                if(budget-work<AxisWork){gaps|=GeometryGap.Budget;return EnvelopeContact.Invalid;}
                work+=AxisWork;
                var t=item.Triangle;
                if(!Point(t.A)||!Point(t.B)||!Point(t.C)||!CameraRegionalSweep.Supported(t))
                {gaps|=GeometryGap.Malformed;return EnvelopeContact.Invalid;}
                var hit=camera.SweepTriangle(t.A,t.B,t.C,d,out _,skin+Cushion);
                if(hit==EnvelopeContact.Invalid){gaps|=GeometryGap.Malformed;return hit;}
                initial|=hit==EnvelopeContact.InitialContact;
                impact|=hit==EnvelopeContact.Impact;
                if(hit!=EnvelopeContact.Clear&&faces!=null)
                {
                    if(work>=budget||faces.Count>=FaceLimit){gaps|=GeometryGap.Budget;return EnvelopeContact.Invalid;}
                    work++;faces.Add(t);
                }
            }
            return initial?EnvelopeContact.InitialContact:impact?EnvelopeContact.Impact:EnvelopeContact.Clear;
        }
        void Consider(Vector3 d,CameraTranslationKind choice)
        {
            double error=Error2(d,wish);
            double forward=(double)d.X*wish.X+(double)d.Y*wish.Y+(double)d.Z*wish.Z;
            if(Norm2(d)<=length&&forward>0&&error<score)
            {best=d;score=error;kind=choice;}
        }
        var faces=new List<MotionTriangle>(8);
        requested=Test(wish,scratch,faces);
        if(requested==EnvelopeContact.Invalid)return Refuse();
        if(requested==EnvelopeContact.InitialContact)return Result(CameraTranslationKind.InitialContact);
        if(requested==EnvelopeContact.Clear){best=wish;return Result(CameraTranslationKind.Requested);}
        // Only a horizontal request can try a vertical wall tangent. All
        // actual candidate sweeps are rechecked; no winding-based safe side.
        if(wish.Z==0)
            foreach(var t in faces)
            {
                if(work>=budget){gaps|=GeometryGap.Budget;return Refuse();}
                work++;
                double ax=(double)t.B.X-t.A.X,ay=(double)t.B.Y-t.A.Y,az=(double)t.B.Z-t.A.Z;
                double bx=(double)t.C.X-t.A.X,by=(double)t.C.Y-t.A.Y,bz=(double)t.C.Z-t.A.Z;
                double nx=ay*bz-az*by,ny=az*bx-ax*bz,nn=nx*nx+ny*ny;
                if(ax*by-ay*bx!=0||nn<=0||!double.IsFinite(nn))continue;
                double k=((double)wish.X*ny-wish.Y*nx)/nn;
                Vector3 d=new((float)(k*ny),(float)(-k*nx),0);
                if(d==Vector3.Zero||Norm2(d)>length||Error2(d,wish)>=score)continue;
                var hit=Test(d,scratch);
                if(hit==EnvelopeContact.Invalid)return Refuse();
                if(hit==EnvelopeContact.Clear)Consider(d,CameraTranslationKind.Tangent);
            }
        double low=0,high=1;
        for(int i=0;i<PrefixSteps;i++)
        {
            double t=(low+high)*.5;
            Vector3 d=new((float)(wish.X*t),(float)(wish.Y*t),(float)(wish.Z*t));
            if(d==Vector3.Zero||d==wish)break;
            var hit=Test(d,scratch);
            if(hit==EnvelopeContact.Invalid)return Refuse();
            if(hit==EnvelopeContact.Clear){low=t;Consider(d,CameraTranslationKind.Prefix);}
            else high=t;
        }
        return Result(kind);
    }
}
#endif
