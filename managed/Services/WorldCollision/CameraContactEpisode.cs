#if CX_CONTACT_CAPTURE
using System.Numerics;

namespace CX.Services.WorldCollision;

// Game-thread-only bounded ledger of possible contacts during interrupted
// clear history. A triangle's originally verified side never changes while
// it is outstanding. Retain finite triangle values even outside the new box.
internal sealed class CameraContactEpisode
{
    private const int Capacity=128;
    private readonly MotionTriangle[] _triangles=new MotionTriangle[Capacity];
    private readonly int[] _sides=new int[Capacity];
    private int _count;
    internal bool Lost { get; private set; }
    internal int Count => _count;
    internal void Reset() { _count=0; Lost=false; }
    internal void Invalidate() => Lost=true;

    internal bool Record(in CameraEnvelope previous,in MotionTriangle t)
    {
        for(int i=0;i<_count;i++)
            if(SameTriangle(_triangles[i],t)) return true;
        if(_count==Capacity) return false;
        int side=previous.ClearSide(t.A,t.B,t.C);
        // A new obstacle must have an unambiguous previous safe side.
        // Straddling the plane outside its finite extent is not enough.
        if(side==0)
        {
            // An exact coplanar shared edge may carry the established side
            // across a triangulation seam. Never infer side across a crease.
            for(int i=0;i<_count;i++)
            {
                int inherited=SharedPlaneSide(_triangles[i],_sides[i],t);
                if(inherited==0) continue;
                if(side!=0 && side!=inherited) return false;
                side=inherited;
            }
        }
        if(side==0) return false;
        _triangles[_count]=t; _sides[_count]=side; _count++;
        return true;
    }

    internal bool Resolve(in CameraEnvelope pose)
    {
        if(Lost) return false;
        for(int i=_count-1;i>=0;i--)
        {
            var t=_triangles[i];
            if(pose.ClearSide(t.A,t.B,t.C)!=_sides[i]) continue;
            // Discharge only on the original side. A clear envelope on the
            // opposite side, or merely outside the finite triangle, is not proof.
            --_count; _triangles[i]=_triangles[_count]; _sides[i]=_sides[_count];
        }
        return _count==0;
    }

    private static int SharedPlaneSide(in MotionTriangle a,int side,in MotionTriangle b)
    {
        int shared=(Has(b,a.A)?1:0)+(Has(b,a.B)?1:0)+(Has(b,a.C)?1:0);
        if(shared!=2) return 0;
        Vector3 n=Vector3.Cross(a.B-a.A,a.C-a.A);
        // Exact predicate on the stored float vertices (no angular or plane
        // tolerance that could extend the safe side to another surface).
        if(Dot(n,b.A-a.A)!=0d || Dot(n,b.B-a.A)!=0d || Dot(n,b.C-a.A)!=0d) return 0;
        double alignment=Dot(n,Vector3.Cross(b.B-b.A,b.C-b.A));
        return alignment>0d ? side : alignment<0d ? -side : 0;
    }
    private static double Dot(Vector3 a,Vector3 b) =>
        (double)a.X*b.X+(double)a.Y*b.Y+(double)a.Z*b.Z;

    private static bool SameTriangle(in MotionTriangle a,in MotionTriangle b) =>
        Has(b,a.A) && Has(b,a.B) && Has(b,a.C);
    private static bool Has(in MotionTriangle t,Vector3 v) => t.A==v || t.B==v || t.C==v;
}
#endif
