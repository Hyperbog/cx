#if CX_CONTACT_CAPTURE
using System;
using System.Collections.Generic;
using System.Numerics;

namespace CX.Services.WorldCollision;

internal enum ObstacleMotionPath { Unspecified,LinearVertices,BoundedDeviation }
internal readonly record struct DeclaredObstacleMotion(SpatialTriangle Start,MotionTriangle Finish,
    ObstacleMotionPath Path,double Deviation=0);
internal readonly record struct DeclaredRelativeSweep(Vector3 Start,Vector3 Finish,double Radius,long From,long Until);
internal enum RelativeSweepKind { Unknown,NoCandidateContact,PotentialContact }
internal readonly record struct RelativeSweepResult(RelativeSweepKind Kind,int FixedContacts,int MovingContacts,
    int Faces,int Work,GeometryGap Gaps)
{
    internal CameraRuntimeBlocker Blockers=>CameraRuntimeBlocker.NativeUnattested|CameraRuntimeBlocker.Incomplete;
}

// Whole observed regional inventory, not just a start-pose camera AABB.
// Every face needs an explicit correspondence and shared interval. Any
// missing/extra/stale declaration invalidates the entire negative result.
internal static class CameraRelativeMotionReference
{
    private const GeometryGap Permanent=GeometryGap.SceneInventory|GeometryGap.Dynamic|GeometryGap.Material;
    private const double Limit=4096,Cushion=.002;
    internal static RelativeSweepResult Unknown(GeometryGap gaps=0,int work=0)=>
        new(RelativeSweepKind.Unknown,0,0,0,work,gaps|Permanent);
    private static double Up(double x)=>Math.BitIncrement(x);
    private static bool Point(Vector3 v)=>FiniteWallFace.Finite(v)&&
        Math.Abs(v.X)<=Limit&&Math.Abs(v.Y)<=Limit&&Math.Abs(v.Z)<=Limit;
    private static bool Amount(double v)=>double.IsFinite(v)&&v>=0&&v<=Limit;
    private static bool Triangle(in MotionTriangle t)=>Point(t.A)&&Point(t.B)&&Point(t.C)&&CameraRegionalSweep.Supported(t);
    private static (uint,uint,int) Key(SpatialTriangle t)=>(t.Object,t.Part,t.Index);

    // Subtract the shared A-vertex translation from the camera chord.
    // Each other vertex has a residual linear displacement; its L1 norm
    // bounds every barycentric residual. Deviation encloses any declared
    // additional per-vertex departure from the linear trajectory.
    // Pure translation has zero residual. No inferred door rotation.
    private static EnvelopeContact Pair(DeclaredRelativeSweep d,DeclaredObstacleMotion m)
    {
        var a=m.Start.Triangle;var b=m.Finish;
        if(!Triangle(a)||!Triangle(b)||!Amount(m.Deviation)||
            m.Path is not (ObstacleMotionPath.LinearVertices or ObstacleMotionPath.BoundedDeviation)||
            (m.Path==ObstacleMotionPath.LinearVertices&&m.Deviation!=0))return EnvelopeContact.Invalid;
        double x=(double)b.A.X-a.A.X,y=(double)b.A.Y-a.A.Y,z=(double)b.A.Z-a.A.Z;
        double Residual(Vector3 p,Vector3 q)=>Up(Up(Up(Math.Abs((double)q.X-p.X-x))+
            Up(Math.Abs((double)q.Y-p.Y-y)))+Up(Math.Abs((double)q.Z-p.Z-z)));
        double residual=Math.Max(Residual(a.B,b.B),Residual(a.C,b.C));
        double ex=(double)d.Finish.X-x,ey=(double)d.Finish.Y-y,ez=(double)d.Finish.Z-z;
        Vector3 relative=new((float)ex,(float)ey,(float)ez);
        if(!Point(relative))return EnvelopeContact.Invalid;
        double rounding=Up(Up(Math.Abs(ex-relative.X)+Math.Abs(ey-relative.Y))+Math.Abs(ez-relative.Z));
        double radius=Up(Up(Up(Up(d.Radius+residual)+m.Deviation)+rounding)+Cushion);
        if(!Amount(radius))return EnvelopeContact.Invalid;
        return CameraSphere.Classify(d.Start,relative,radius,a);
    }

    internal static RelativeSweepResult Review(CameraSpatialStore store,GeometryRevision rev,
        Vector3 regionLo,Vector3 regionHi,DeclaredRelativeSweep d,ReadOnlySpan<DeclaredObstacleMotion> motions,
        Span<SpatialTriangle> scratch,int budget)
    {
        if(rev==default||rev!=store.Revision||budget<=0||d.From<0||d.Until<=d.From||
            !Point(d.Start)||!Point(d.Finish)||!Amount(d.Radius)||d.Radius<=0||
            !Point(regionLo)||!Point(regionHi)||motions.Length>CameraSpatialIndex.MaxEntries||
            !CameraRegionalSweep.Bounds(d.Start,d.Finish,d.Radius+Cushion,out var lo,out var hi))return Unknown();
        for(int i=0;i<3;i++)if(lo[i]<regionLo[i]||hi[i]>regionHi[i])return Unknown();
        var q=store.Query(rev,regionLo,regionHi,scratch,budget);
        var gaps=q.Gaps|Permanent;int work=q.Work;
        if(q.Kind!=SpatialQueryKind.Candidates||(gaps&~Permanent)!=0||q.Count!=motions.Length)
            return Unknown(gaps,work);
        var declared=new Dictionary<(uint,uint,int),DeclaredObstacleMotion>();
        foreach(ref readonly var m in motions)
        {
            if(work>=budget)return Unknown(gaps|GeometryGap.Budget,work);
            work++;
            if(!declared.TryAdd(Key(m.Start),m))return Unknown(gaps|GeometryGap.SceneInventory,work);
        }
        int fixedHits=0,movingHits=0;
        foreach(ref readonly var face in scratch[..q.Count])
        {
            if(budget-work<64)return Unknown(gaps|GeometryGap.Budget,work);
            work+=64;
            if(!declared.TryGetValue(Key(face),out var m)||m.Start!=face)
                return Unknown(gaps|GeometryGap.SceneInventory,work);
            var hit=Pair(d,m);
            if(hit==EnvelopeContact.Invalid)return Unknown(gaps|GeometryGap.Malformed,work);
            if(hit==EnvelopeContact.Clear)continue;
            if(m.Start.Triangle==m.Finish&&m.Deviation==0)fixedHits++;else movingHits++;
        }
        // These are counts of potentially contacting faces, not distinct
        // obstacles or TOIs. No sequential contact correction or escape.
        return new(fixedHits+movingHits==0?RelativeSweepKind.NoCandidateContact:RelativeSweepKind.PotentialContact,
            fixedHits,movingHits,q.Count,work,gaps);
    }
}
#endif
