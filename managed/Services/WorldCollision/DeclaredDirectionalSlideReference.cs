#if CX_CONTACT_CAPTURE
using System;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal enum DeclaredSlideKind { Unknown,InitialContact,Requested,Prefix,Tangent,ApproachSlide,Hold }
internal readonly record struct DeclaredSlideResult(DeclaredSlideKind Kind,Vector3 Via,Vector3 End,
    FiniteContactRole Initial,FiniteContactRole Requested,FiniteContactRole Selected,
    GeometryGap Gaps,int Tests,int Work);

// Counterfactual fixed-pose horizontal translation over stationary finite
// geometry. Body barrier candidates constrain selection; equipment, view,
// and horizontal support contacts are reported, NOT certified harmless.
// A changed direction must not reuse an animated or dynamic interval.
internal static class DeclaredDirectionalSlideReference
{
    private const int PrefixSteps=10;
    private const GeometryGap Permanent=GeometryGap.SceneInventory|GeometryGap.Material|GeometryGap.Dynamic;
    private static bool Blocked(FiniteIntervalResult r)=>(r.Swept&FiniteContactRole.BodyBarrier)!=0;
    private static double Distance2(Vector3 a,Vector3 b)
    {
        double x=(double)a.X-b.X,y=(double)a.Y-b.Y,z=(double)a.Z-b.Z;
        return x*x+y*y+z*z;
    }
    private static double Progress(Vector3 from,Vector3 to,Vector3 root,Vector3 target)=>
        ((double)to.X-from.X)*((double)target.X-root.X)+((double)to.Y-from.Y)*((double)target.Y-root.Y);
    private static float Lower(double x){float f=(float)x;return f>x?MathF.BitDecrement(f):f;}
    private static float Upper(double x){float f=(float)x;return f<x?MathF.BitIncrement(f):f;}
    internal static SampleBodyBox Shift(SampleBodyBox box,Vector3 root,Vector3 at)
    {
        Vector3 lo=box.Lo,hi=box.Hi;
        for(int j=0;j<2;j++)
        {
            if(at[j]==root[j])continue;
            double d=(double)at[j]-root[j];
            lo[j]=Lower(Math.BitDecrement((double)lo[j]+Math.BitDecrement(d)));
            hi[j]=Upper(Math.BitIncrement((double)hi[j]+Math.BitIncrement(d)));
        }
        return new(lo,hi,true);
    }

    internal static DeclaredSlideResult Review(DeclaredFiniteScope scope,Vector3 root,Vector3 target,
        ReadOnlySpan<DeclaredFinitePart> parts,ReadOnlySpan<DeclaredFiniteFace> faces,GeometryGap gaps,int budget,
        bool reuseRequestedContacts=true)
    {
        gaps|=Permanent;int work=0,tests=0;
        FiniteContactRole initial=0,requested=0,selected=0;
        Vector3 via=root,end=root;
        DeclaredSlideKind kind=DeclaredSlideKind.Hold;
        DeclaredSlideResult Unknown(GeometryGap why)=>new(DeclaredSlideKind.Unknown,root,root,0,0,0,gaps|why,tests,work);
        DeclaredSlideResult Result(DeclaredSlideKind k)=>new(k,via,end,initial,requested,selected,gaps,tests,work);
        bool Charge(int n){if(n>budget-work)return false;work+=n;return true;}
        if(!scope.Valid||budget<=0||root.Z!=target.Z||
            !CameraRegionalSweep.Bounds(root,target,1,out _,out _)||
            parts.Length==0||parts.Length>ActorClearanceReference.MaxParts||
            faces.Length==0||faces.Length>CameraGeometrySnapshot.MaxTriangles||(gaps&~Permanent)!=0)
            return Unknown(GeometryGap.Malformed);
        bool body=false;
        foreach(ref readonly var p in parts)
        {
            if(!Charge(1))return Unknown(GeometryGap.Budget);
            if(p.Start!=p.End||p.VertexReserve!=0||!p.Start.Supported||
                (p.Role==FinitePartRole.Body&&p.Owner!=scope.Actor))return Unknown(GeometryGap.Transform);
            body|=p.Role==FinitePartRole.Body;
        }
        if(!body)return Unknown(GeometryGap.SceneInventory);
        foreach(ref readonly var f in faces)
        {
            if(!Charge(1))return Unknown(GeometryGap.Budget);
            if(f.Start!=f.End||f.VertexReserve!=0||
                (f.Role==FiniteFaceRole.SupportCandidate&&(f.Start.A.Z!=f.Start.B.Z||f.Start.A.Z!=f.Start.C.Z)))
                return Unknown(GeometryGap.Transform);
        }

        // Reuse one buffer. Each counterfactual segment uses freshly
        // translated outward boxes from the immutable original pose.
        var buffer=new DeclaredFinitePart[parts.Length];
        FiniteIntervalResult Test(Vector3 a,Vector3 b,ReadOnlySpan<DeclaredFinitePart> source,
            ReadOnlySpan<DeclaredFiniteFace> obstacles,Span<byte> blocking=default)
        {
            if(!Charge(source.Length))return new(FiniteIntervalKind.Unknown,0,0,0,gaps|GeometryGap.Budget,0,0);
            for(int i=0;i<source.Length;i++)
            {
                var p=source[i];
                buffer[i]=p with {Start=Shift(p.Start,root,a),End=Shift(p.Start,root,b)};
            }
            tests++;
            var r=DeclaredFiniteIntervalReference.Review(scope,buffer,obstacles,gaps,budget-work,blocking);
            work+=r.Work;gaps|=r.Gaps;return r;
        }
        var at=Test(root,root,parts,faces);
        if(at.Kind==FiniteIntervalKind.Unknown)return Unknown(at.Gaps);
        initial=selected=at.Swept;
        if(Blocked(at))return Result(DeclaredSlideKind.InitialContact);
        // Full requested-path review already tests every pair. Keep its
        // per-face body/barrier verdict only within this synchronous review.
        // Bounded stack use; larger valid inventories use at most 8192 bytes.
        // The false option retains the old scan for offline differential tests.
        Span<byte> blocking=reuseRequestedContacts
            ?(faces.Length<=256?stackalloc byte[faces.Length]:new byte[faces.Length])
            :Span<byte>.Empty;
        var full=Test(root,target,parts,faces,blocking);
        if(full.Kind==FiniteIntervalKind.Unknown)return Unknown(full.Gaps);
        requested=full.Swept;
        if(!Blocked(full)){end=target;selected=full.Swept;return Result(DeclaredSlideKind.Requested);}
        double length=Distance2(root,target),score=length,limit=Math.Sqrt(length);
        bool Better(Vector3 a,Vector3 b)
        {
            if(b==a||Progress(a,b,root,target)<=0||Distance2(b,target)>=score)return false;
            double cost=Math.Sqrt(Distance2(root,a))+Math.Sqrt(Distance2(a,b));
            return cost<=limit;
        }
        void Choose(Vector3 a,Vector3 b,FiniteContactRole contacts,DeclaredSlideKind k)
        {via=a;end=b;selected=contacts;kind=k;score=Distance2(b,target);}

        // For fixed geometry, only accept individually checked prefixes.
        // This search is not an exact contact time or maximal-path proof.
        Vector3 prefix=root;FiniteContactRole prefixContacts=initial;double low=0,high=1;
        for(int i=0;i<PrefixSteps;i++)
        {
            double mid=(low+high)*.5;
            Vector3 b=new((float)(root.X+((double)target.X-root.X)*mid),
                (float)(root.Y+((double)target.Y-root.Y)*mid),root.Z);
            if(b==root||b==target)break;
            var r=Test(root,b,parts,faces);
            if(r.Kind==FiniteIntervalKind.Unknown)return Unknown(r.Gaps);
            if(Blocked(r)){high=mid;continue;}
            low=mid;prefix=b;prefixContacts=r.Swept;
            if(Better(root,b))Choose(root,b,r.Swept,DeclaredSlideKind.Prefix);
        }

        for(int i=0;i<faces.Length;i++)
        {
            if(!Charge(1))return Unknown(GeometryGap.Budget);
            var f=faces[i];if(f.Role!=FiniteFaceRole.BarrierCandidate)continue;
            var t=f.Start;
            double ax=(double)t.B.X-t.A.X,ay=(double)t.B.Y-t.A.Y,az=(double)t.B.Z-t.A.Z;
            double bx=(double)t.C.X-t.A.X,by=(double)t.C.Y-t.A.Y,bz=(double)t.C.Z-t.A.Z;
            double nx=ay*bz-az*by,ny=az*bx-ax*bz,nz=ax*by-ay*bx,nn=nx*nx+ny*ny;
            if(nz!=0||nn<=0||!double.IsFinite(nn))continue;
            if(reuseRequestedContacts)
            {
                if(blocking[i]==0)continue;
            }
            else
            {
                var pair=Test(root,target,parts,faces.Slice(i,1));
                if(pair.Kind==FiniteIntervalKind.Unknown)return Unknown(pair.Gaps);
                if(!Blocked(pair))continue;
            }
            // A candidate tangent only, not a contact normal or safe-side
            // declaration. Test from root and from the verified prefix.
            for(int leg=0;leg<2;leg++)
            {
                Vector3 a=leg==0?root:prefix;
                if(leg==1&&a==root)continue;
                double dx=(double)target.X-a.X,dy=(double)target.Y-a.Y;
                double k=(dx*ny-dy*nx)/nn;
                Vector3 b=new((float)(a.X+k*ny),(float)(a.Y-k*nx),root.Z);
                if(!FiniteWallFace.Finite(b)||!Better(a,b))continue;
                var r=Test(a,b,parts,faces);
                if(r.Kind==FiniteIntervalKind.Unknown)return Unknown(r.Gaps);
                if(!Blocked(r))Choose(a,b,r.Swept|(leg==0?initial:prefixContacts),
                    leg==0?DeclaredSlideKind.Tangent:DeclaredSlideKind.ApproachSlide);
            }
        }
        return Result(kind);
    }
}
#endif
